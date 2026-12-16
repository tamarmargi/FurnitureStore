using System.Globalization;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.BL.Mapping;
using Store.BL.Results;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Orders;

/// <summary>עדכון הזמנות בממשק הניהול (F29, R6, R7, R8): סטטוס, Bulk, הערות פנימיות ומועד הובלה.</summary>
public interface IAdminOrderCommandService
{
    /// <summary>
    /// מעביר הזמנה לסטטוס חדש לפי טבלת המעברים, עם RowVersion (R6) ורשומת Audit באותה שמירה (R7). ביטול או החזרה של
    /// הזמנה ששולמה מחזירים את המלאי. קלט לא תקין זורק ValidationException.
    /// </summary>
    Task<UpdateOrderResult> UpdateStatusAsync(int id, UpdateOrderStatusRequest request, string actor, CancellationToken ct);

    /// <summary>מעדכן את ההערות הפנימיות, ובהזמנה שתואמה לה הובלה גם את מועד ההובלה. קלט לא תקין זורק ValidationException.</summary>
    Task<UpdateOrderResult> UpdateDetailsAsync(int id, UpdateOrderDetailsRequest request, string actor, CancellationToken ct);

    /// <summary>
    /// מעדכן סטטוס של עד 100 הזמנות, כל אחת בנפרד (Partial Success, D5). קלט לא תקין (למשל יותר מ-100) זורק
    /// ValidationException, ואז אף הזמנה לא מתעדכנת.
    /// </summary>
    Task<BulkUpdateResultDto> BulkUpdateStatusAsync(BulkUpdateOrderStatusRequest request, string actor, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository של הניהול.</summary>
public sealed class AdminOrderCommandService(
    IAdminOrderRepository orders,
    ICatalogCache catalogCache,
    IDashboardCache dashboardCache,
    IValidator<UpdateOrderStatusRequest> statusValidator,
    IValidator<UpdateOrderDetailsRequest> detailsValidator,
    IValidator<BulkUpdateOrderStatusRequest> bulkValidator,
    ILogger<AdminOrderCommandService> logger) : IAdminOrderCommandService
{
    private const int MaxAttempts = 3;

    // העדכון הנוכחי שינה מלאי או מכירות, ולכן ה-Cache של הקטלוג מתרענן אחרי שהשמירה הצליחה (ולא לפניה).
    private bool _catalogChanged;

    private enum Outcome { Updated, NotFound, Conflict, Busy, Invalid }

    /// <summary>מה קרה בעדכון של הזמנה אחת. Status ו-RowVersion = המצב אחרי העדכון, או המצב העדכני כשלא עודכנה.</summary>
    private sealed record Attempt(Outcome Outcome, OrderStatus? Status = null, byte[]? RowVersion = null, string? Error = null);

    /// <summary>סטטוס לא מוכר או מעבר שאינו בטבלה: 422 עם הסבר. RowVersion ישן: 409 עם המצב העדכני.</summary>
    public async Task<UpdateOrderResult> UpdateStatusAsync(int id, UpdateOrderStatusRequest request, string actor,
        CancellationToken ct)
    {
        await statusValidator.EnsureValidAsync(request, ct);
        if (OrderStatusTransitions.Parse(request.NewStatus) is not { } target)
        {
            return new UpdateOrderResult.InvalidTransition($"הסטטוס \"{request.NewStatus}\" לא מוכר.");
        }

        var attempt = await ApplyAsync(id, RowVersions.Decode(request.RowVersion)!,
            (order, now, token) => ChangeStatusAsync(order, target, request.Note, request.DeliveryDate,
                request.DeliveryWindow, request.RefundedAmount, request.CancellationFee, actor, now, token), ct);
        return await ToResultAsync(id, attempt, ct);
    }

    /// <summary>
    /// עדכון חלקי: שדה שלא נשלח לא משתנה, והערות ריקות מוחקות את ההערות. שינוי מועד ההובלה מותר רק בסטטוס "תואמה
    /// הובלה", ונרשם בהיסטוריה עם המועד החדש, כדי שיהיה ברור מתי ההובלה נדחתה ומי דחה אותה. סכום ההחזר ודמי הביטול
    /// מתעדכנים רק בהזמנה ששולמה ובוטלה או הוחזרה.
    /// </summary>
    public async Task<UpdateOrderResult> UpdateDetailsAsync(int id, UpdateOrderDetailsRequest request, string actor,
        CancellationToken ct)
    {
        await detailsValidator.EnsureValidAsync(request, ct);

        var attempt = await ApplyAsync(id, RowVersions.Decode(request.RowVersion)!, (order, now, _) =>
        {
            if (request.InternalNotes is not null)
            {
                order.InternalNotes = string.IsNullOrWhiteSpace(request.InternalNotes) ? null : request.InternalNotes.Trim();
            }

            if (request.RefundedAmount is not null || request.CancellationFee is not null)
            {
                if (!OrderStatusTransitions.RequiresNote(order.Status) || order.PaidAt is null)
                {
                    return Task.FromResult<string?>("סכום החזר נרשם רק בהזמנה ששולמה ובוטלה או הוחזרה.");
                }

                if (SetRefund(order, request.RefundedAmount ?? order.RefundedAmount ?? 0,
                        request.CancellationFee ?? order.CancellationFee ?? 0, actor, now) is { } refundError)
                {
                    return Task.FromResult<string?>(refundError);
                }
            }

            if (request.DeliveryDate is not { } date)
            {
                return Task.FromResult<string?>(null);
            }

            if (order.Status != OrderStatus.DeliveryScheduled)
            {
                return Task.FromResult<string?>("אפשר לשנות מועד הובלה רק בהזמנה שתואמה לה הובלה.");
            }

            if (order.DeliveryDate != date || order.DeliveryWindow != request.DeliveryWindow)
            {
                order.DeliveryDate = date;
                order.DeliveryWindow = request.DeliveryWindow;
                order.StatusHistory.Add(new OrderStatusHistory
                {
                    PreviousStatus = order.Status,
                    NewStatus = order.Status,
                    ChangedAt = now,
                    ChangedBy = actor,
                    Note = $"מועד ההובלה שונה ל-{date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}, {request.DeliveryWindow}.",
                });
            }

            return Task.FromResult<string?>(null);
        }, ct);
        return await ToResultAsync(id, attempt, ct);
    }

    /// <summary>
    /// כל הזמנה נטענת, נבדקת ונשמרת לבד, כך שהתנגשות או מעבר לא מותר באחת לא עוצרים את השאר. התוצאה מפרטת לכל
    /// הזמנה: updated עם ה-RowVersion החדש, notFound, conflict או invalidTransition עם הסטטוס הנוכחי.
    /// </summary>
    public async Task<BulkUpdateResultDto> BulkUpdateStatusAsync(BulkUpdateOrderStatusRequest request, string actor,
        CancellationToken ct)
    {
        await bulkValidator.EnsureValidAsync(request, ct);
        var target = OrderStatusTransitions.Parse(request.NewStatus)!.Value;

        var results = new List<BulkItemResultDto>(request.Items.Count);
        foreach (var item in request.Items)
        {
            var attempt = await ApplyAsync(item.Id, RowVersions.Decode(item.RowVersion)!,
                (order, now, token) => ChangeStatusAsync(order, target, request.Note, null, null, null, null, actor, now, token), ct);
            results.Add(attempt.Outcome switch
            {
                Outcome.Updated => new BulkItemResultDto(item.Id, BulkItemResults.Updated,
                    RowVersion: RowVersions.Encode(attempt.RowVersion!)),
                Outcome.NotFound => new BulkItemResultDto(item.Id, BulkItemResults.NotFound),
                Outcome.Conflict => new BulkItemResultDto(item.Id, BulkItemResults.Conflict,
                    CurrentStatus: attempt.Status?.ToString(), Error: "ההזמנה עודכנה בינתיים."),
                Outcome.Busy => new BulkItemResultDto(item.Id, BulkItemResults.Conflict,
                    CurrentStatus: attempt.Status?.ToString(), Error: "ההזמנה, המלאי או הקופון שלה התעדכנו באותו רגע. אפשר לנסות שוב."),
                _ => new BulkItemResultDto(item.Id, BulkItemResults.InvalidTransition,
                    CurrentStatus: attempt.Status?.ToString(), Error: attempt.Error),
            });
        }

        var updated = results.Count(r => r.Result == BulkItemResults.Updated);
        logger.LogInformation("Bulk order status update to {Status}: {Updated} updated, {Failed} not updated",
            target, updated, results.Count - updated);
        return new BulkUpdateResultDto(updated, results.Count - updated, results);
    }

    /// <summary>
    /// עדכון אחד של הזמנה: טוען אותה, משווה RowVersion לזה שהמנהלת ראתה, מריץ את השינוי ושומר. אם השמירה נכשלה
    /// בגלל שינוי מקביל, טוען שוב: הזמנה שהשתנתה = Conflict; וריאציה שהשתנתה (למשל תשלום שהוריד מלאי באותו רגע) =
    /// ניסיון נוסף, עד 3, ואחריהם Busy (ההזמנה עצמה לא השתנתה, ואפשר לנסות שוב).
    /// </summary>
    private async Task<Attempt> ApplyAsync(int id, byte[] rowVersion,
        Func<Order, DateTime, CancellationToken, Task<string?>> change, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            orders.ClearTracking();
            var order = await orders.FindForUpdateAsync(id, ct);
            if (order is null)
            {
                return new Attempt(Outcome.NotFound);
            }

            if (!order.RowVersion.AsSpan().SequenceEqual(rowVersion))
            {
                return new Attempt(Outcome.Conflict, order.Status, order.RowVersion);
            }

            var currentStatus = order.Status;
            _catalogChanged = false;
            if (await change(order, DateTime.UtcNow, ct) is { } error)
            {
                orders.ClearTracking();
                return new Attempt(Outcome.Invalid, currentStatus, order.RowVersion, error);
            }

            if (await orders.TrySaveChangesAsync(ct))
            {
                if (_catalogChanged)
                {
                    catalogCache.Invalidate();
                }

                dashboardCache.Invalidate();

                if (order.Status != currentStatus)
                {
                    logger.LogInformation("Order {OrderNumber} moved from {From} to {To}", order.OrderNumber, currentStatus, order.Status);
                }

                return new Attempt(Outcome.Updated, order.Status, order.RowVersion);
            }
        }

        orders.ClearTracking();
        var latest = await orders.FindForUpdateAsync(id, ct);
        if (latest is null)
        {
            return new Attempt(Outcome.NotFound);
        }

        return latest.RowVersion.AsSpan().SequenceEqual(rowVersion)
            ? new Attempt(Outcome.Busy, latest.Status, latest.RowVersion)
            : new Attempt(Outcome.Conflict, latest.Status, latest.RowVersion);
    }

    /// <summary>
    /// מעבר סטטוס לפי הטבלה, עם רשומת Audit. תיאום הובלה שומר תאריך וחלון שעות; חזרה ל"מוכנה להובלה" מוחקת אותם (ההובלה
    /// נדחתה ותתואם מחדש); ביטול שומר את זמן הביטול; ביטול או החזרה אחרי תשלום מחייבים סכום החזר (0 מותר), שומרים אותו
    /// ואת דמי הביטול, ומחזירים את המלאי. null = הצליח.
    /// </summary>
    private async Task<string?> ChangeStatusAsync(Order order, OrderStatus target, string? note, DateOnly? deliveryDate,
        string? deliveryWindow, decimal? refundedAmount, decimal? cancellationFee, string actor, DateTime now,
        CancellationToken ct)
    {
        var previous = order.Status;
        if (!OrderStatusTransitions.CanMove(previous, target))
        {
            return target == OrderStatus.Paid
                ? "הזמנה מסומנת כשולמה רק אחרי אישור התשלום מנדרים פלוס."
                : $"אי אפשר להעביר הזמנה מ\"{OrderStatusTransitions.Label(previous)}\" ל\"{OrderStatusTransitions.Label(target)}\".";
        }

        if (OrderStatusTransitions.RequiresNote(target))
        {
            if (order.PaidAt is null && (refundedAmount is not null || cancellationFee is not null))
            {
                return "בהזמנה שלא שולמה אין החזר כספי.";
            }

            if (order.PaidAt is not null)
            {
                if (refundedAmount is not { } refund)
                {
                    return "בביטול או בהחזרה של הזמנה ששולמה יש להזין את סכום ההחזר (0 אם לא הוחזר), בכל הזמנה בנפרד.";
                }

                if (SetRefund(order, refund, cancellationFee ?? 0, actor, now) is { } refundError)
                {
                    return refundError;
                }
            }
        }

        if (target == OrderStatus.Cancelled)
        {
            // ביטול לפני תשלום מחזיר את השימוש בקופון (D41); לפני שינוי הסטטוס, כי הכלל בודק אותו.
            OrderCoupons.Release(order);
        }

        order.Status = target;
        switch (target)
        {
            case OrderStatus.DeliveryScheduled:
                order.DeliveryDate = deliveryDate;
                order.DeliveryWindow = deliveryWindow;
                break;
            case OrderStatus.ReadyForDelivery when previous == OrderStatus.DeliveryScheduled:
                order.DeliveryDate = null;
                order.DeliveryWindow = null;
                break;
            case OrderStatus.Cancelled:
                order.CancelledAt = now;
                break;
        }


        if (OrderStatusTransitions.RestoresStock(previous, target))
        {
            await RestoreStockAsync(order, ct);
        }

        order.StatusHistory.Add(new OrderStatusHistory
        {
            PreviousStatus = previous,
            NewStatus = target,
            ChangedAt = now,
            ChangedBy = actor,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        });
        return null;
    }

    /// <summary>
    /// שומר את סכום ההחזר ודמי הביטול, שיחד לא עולים על סכום ההזמנה. כשהסכום שהוחזר משתנה, ההפרש נרשם ביומן ההחזרים עם
    /// התאריך ומי רשם (D32), ו-RefundedAt = עכשיו. null = הצליח.
    /// </summary>
    private static string? SetRefund(Order order, decimal refundedAmount, decimal cancellationFee, string actor, DateTime now)
    {
        if (refundedAmount + cancellationFee > order.Total)
        {
            return $"סכום ההחזר ודמי הביטול יחד ({refundedAmount + cancellationFee:0.##}) גבוהים מסכום ההזמנה ({order.Total:0.##}).";
        }

        var difference = refundedAmount - (order.RefundedAmount ?? 0);
        if (difference != 0)
        {
            order.Refunds.Add(new OrderRefundEntry { Amount = difference, RecordedAt = now, RecordedBy = actor });
            order.RefundedAt = now;
        }

        order.RefundedAmount = refundedAmount;
        order.CancellationFee = cancellationFee;
        return null;
    }

    /// <summary>
    /// מחזיר למלאי בדיוק את מה שירד בתשלום (StockTaken), מוריד את SalesCount בכמות שהוזמנה (לא מתחת ל-0, D22), ומעדכן
    /// את השדות המחושבים של המוצר. הכול נשמר באותה שמירה של הסטטוס, וה-Cache של הקטלוג מתרענן אחריה.
    /// </summary>
    private async Task RestoreStockAsync(Order order, CancellationToken ct)
    {
        var lines = order.Items.Where(i => i.VariantId is not null).ToList();
        if (lines.Count == 0)
        {
            return;
        }

        var variants = await orders.GetVariantsForStockAsync(lines.Select(i => i.VariantId!.Value).Distinct().ToList(), ct);
        foreach (var variant in variants)
        {
            var variantLines = lines.Where(i => i.VariantId == variant.Id).ToList();
            var taken = variantLines.Sum(i => i.StockTaken);
            if (variant.Stock is { } stock && taken > 0)
            {
                variant.Stock = stock + taken;
            }

            variant.Product.SalesCount = Math.Max(0, variant.Product.SalesCount - variantLines.Sum(i => i.Quantity));
        }

        foreach (var line in lines)
        {
            line.StockTaken = 0;
        }

        foreach (var product in variants.Select(v => v.Product).Distinct())
        {
            product.RecalculateFromVariants();
        }

        _catalogChanged = true;
    }

    /// <summary>ממפה את תוצאת העדכון לתוצאה של ה-API, עם הפרטים העדכניים מהמסד.</summary>
    private async Task<UpdateOrderResult> ToResultAsync(int id, Attempt attempt, CancellationToken ct)
    {
        if (attempt.Outcome == Outcome.Invalid)
        {
            return new UpdateOrderResult.InvalidTransition(attempt.Error!);
        }

        var details = await orders.GetDetailsAsync(id, ct);
        if (details is null || attempt.Outcome == Outcome.NotFound)
        {
            return new UpdateOrderResult.NotFound();
        }

        var dto = AdminOrderMapping.ToDetails(details);
        return attempt.Outcome switch
        {
            Outcome.Updated => new UpdateOrderResult.Success(dto),
            Outcome.Busy => new UpdateOrderResult.Busy(),
            _ => new UpdateOrderResult.Conflict(dto),
        };
    }
}
