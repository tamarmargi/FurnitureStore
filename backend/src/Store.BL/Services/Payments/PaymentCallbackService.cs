using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Caching;
using Store.BL.Dtos.Payments;
using Store.BL.Results;
using Store.BL.Services.Email;
using Store.BL.Services.Orders;
using Store.DAL.Entities;
using Store.DAL.Repositories;
using CartEntity = Store.DAL.Entities.Cart;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.BL.Services.Payments;

/// <summary>טיפול בעסקה מנדרים פלוס (R5, D14, D82). רק כאן הזמנה מסומנת כשולמה.</summary>
public interface IPaymentCallbackService
{
    /// <summary>
    /// רושם עסקה מוצלחת, ואם הכול תואם מסמן את ההזמנה כשולמה. עסקה כפולה לא משנה דבר; ניסיון שנכשל לא נרשם. את המקור
    /// (חתימה על ה-callback) בודק ה-Controller לפני הקריאה. מזהה עסקה חסר או ארוך מדי זורק ValidationException.
    /// </summary>
    Task<PaymentCallbackResult> HandleAsync(PaymentNotification notification, CancellationToken ct);
}

/// <summary>
/// הכול נשמר ב-SaveChanges אחד (טרנזקציה אחת): העסקה, הסטטוס ורשומת ה-Audit, המלאי ו-SalesCount, הסרת הפריטים
/// מהסל, ושני המיילים בתור. התנגשות עם שינוי מקביל (ביטול אוטומטי, callback כפול, קנייה מקבילה של אותה וריאציה)
/// = התחלה מחדש, שבה בדיקת הכפילות או הסטטוס העדכני קובעים מה לעשות.
/// </summary>
public sealed class PaymentCallbackService(
    IPaymentRepository payments,
    ICatalogCache catalogCache,
    IDashboardCache dashboardCache,
    IOptions<StoreOptions> storeOptions,
    ILogger<PaymentCallbackService> logger) : IPaymentCallbackService
{
    public const string CallbackActor = "system:nedarim-callback";
    public const string ReconciliationActor = "system:nedarim-reconciliation";
    // Payments for the same product all update its row (SalesCount, stock fields), so a burst of payments collides;
    // nedarim does not resend a callback, so retry generously with a random wait that spreads the attempts apart.
    private const int MaxAttempts = 10;
    private const int RetryDelayMs = 25;
    private const int MaxTransactionIdLength = 100;

    /// <summary>
    /// ניסיון שנכשל חוזר מיד; עסקה מוצלחת נבדקת (מזהה) ומטופלת עד 10 פעמים כשיש התנגשות, עם המתנה אקראית שגדלה בין
    /// הניסיונות, כדי שתשלומים רבים על אותו מוצר באותו רגע לא ייכשלו.
    /// </summary>
    public async Task<PaymentCallbackResult> HandleAsync(PaymentNotification notification, CancellationToken ct)
    {
        if (!notification.Approved)
        {
            return new PaymentCallbackResult.AttemptFailed();
        }

        if (string.IsNullOrWhiteSpace(notification.HistoryId) || notification.HistoryId.Trim().Length > MaxTransactionIdLength)
        {
            throw new ValidationException(nameof(PaymentNotification.HistoryId), "מזהה העסקה חסר או לא תקין.");
        }

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (await TryHandleAsync(notification, ct) is { } result)
            {
                return result;
            }

            if (attempt < MaxAttempts)
            {
                await Task.Delay(Random.Shared.Next(RetryDelayMs, RetryDelayMs * (attempt + 1)), ct);
            }
        }

        logger.LogError("Payment {Source} kept conflicting with concurrent changes; reconciliation will pick it up",
            notification.Source);
        return new PaymentCallbackResult.Busy();
    }

    /// <summary>
    /// ניסיון אחד. הסדר: כפילות → ההזמנה (לפי העסקה שנפתחה לה, או לפי מספר מההתאמה) → טוקן (Param2) → סכום → סטטוס
    /// ההזמנה. כל חריגה נשמרת כעסקה עם סיבה לטיפול, ולא נזרקת (D14). null = התנגשות.
    /// </summary>
    private async Task<PaymentCallbackResult?> TryHandleAsync(PaymentNotification notification, CancellationToken ct)
    {
        var transactionId = notification.HistoryId!.Trim();
        var existing = await payments.FindTransactionAsync(transactionId, ct);
        var now = DateTime.UtcNow;
        var order = notification.OrderNumber is { } number ? await payments.FindOrderByNumberAsync(number, ct)
            : string.IsNullOrWhiteSpace(notification.CreatedId) ? null
            : await payments.FindOrderByPaymentTransactionAsync(notification.CreatedId.Trim(), ct);
        if (existing is not null && !CanReopen(existing))
        {
            // ההתאמה קלטה את העסקה לפני שה-callback הגיע: callback תואם מאשר אותה, וההתראה נסגרת.
            if (existing is { Source: PaymentSource.Reconciliation, AttentionReason: PaymentAttentionReason.MissingCallback }
                && MatchesCallback(notification, order) && existing.OrderId == order!.Id)
            {
                return await ConfirmReconciledAsync(existing, order, ct);
            }

            return new PaymentCallbackResult.AlreadyProcessed(existing.Order?.OrderNumber);
        }

        // אותו חיוב שההתאמה קלטה עם מזהה אחר (בביט או בהעברה המזהה ב-callback עשוי להיות שונה מזה שבהיסטוריה).
        if (existing is null && notification.Source == PaymentSource.Callback && order is not null
            && MatchesCallback(notification, order)
            && await payments.FindReconciledTransactionAsync(order.Id, notification.Amount!.Value, ct) is { } reconciled)
        {
            return await ConfirmReconciledAsync(reconciled, order, ct);
        }

        var amount = notification.Amount;
        var (status, reason) = Classify(notification, order, amount);

        PaymentTransaction transaction;
        if (existing is not null)
        {
            // עסקה שנרשמה קודם כלא שייכת להזמנה: רק עסקה שמתאימה עכשיו להזמנה מחליפה אותה.
            if (reason is PaymentAttentionReason.NoMatchingOrder or PaymentAttentionReason.NonceMismatch)
            {
                return new PaymentCallbackResult.AlreadyProcessed(existing.Order?.OrderNumber);
            }

            // גם אם המנהלת כבר סגרה את ההתראה: הכסף התקבל על הזמנה אמיתית, ולכן הסגירה הקודמת כבר לא רלוונטית.
            transaction = existing;
            transaction.ResolvedAt = null;
            transaction.ResolvedBy = null;
            transaction.ResolutionNote = null;
        }
        else
        {
            transaction = new PaymentTransaction { ProviderTransactionId = transactionId, Source = notification.Source };
            payments.AddTransaction(transaction);
        }

        transaction.OrderId = order?.Id;
        transaction.Amount = amount ?? 0;
        transaction.Installments = Math.Clamp(notification.Installments ?? 1, 1, OrderLimits.MaxInstallments);
        transaction.ApprovalNumber = notification.Confirmation;
        transaction.ReceivedAt = now;
        transaction.VerifiedAt = now;
        transaction.RawPayload = notification.RawPayload;
        transaction.Status = status;
        transaction.AttentionReason = reason;

        // עסקה שנמצאה רק בהתאמה עם ההיסטוריה (מקור מאומת במפתח ה-API) מסמנת את ההזמנה כשולמה, כדי שהזמנה ששולמה לא
        // תבוטל אחרי 24 שעות; היא נשארת מסומנת MissingCallback, כדי שהמנהלת תדע שה-callback לא הגיע.
        var paid = status == PaymentTransactionStatus.Approved
                   && reason is PaymentAttentionReason.None or PaymentAttentionReason.MissingCallback;
        if (paid)
        {
            await MarkPaidAsync(order!, transaction, now, ct);
        }

        // הזמנה שבוטלה לפני תשלום החזירה את השימוש בקופון (D41), אבל הלקוח שילם בכל זאת במחיר המוזל: השימוש נספר שוב,
        // גם מעבר למכסה, כי הכסף כבר התקבל. הזמנה ששולמה קודם ובוטלה אחר כך לא החזירה שימוש, ולכן לא נספרת שוב.
        if (reason == PaymentAttentionReason.PaidAfterCancel && order is { PaidAt: null, Coupon: { } coupon })
        {
            coupon.UsedCount++;
        }

        if (!await payments.TrySaveChangesAsync(ct))
        {
            return null;
        }

        // הזמנה ששולמה או עסקה לטיפול משנות את לוח הבקרה.
        dashboardCache.Invalidate();
        if (paid)
        {
            // המלאי השתנה, ולכן גם "החל מ" בתפריט (D23).
            catalogCache.Invalidate();
            logger.LogInformation("Order {OrderNumber} paid ({Source})", order!.OrderNumber, notification.Source);
            return transaction.AttentionReason == PaymentAttentionReason.None
                ? new PaymentCallbackResult.Paid(order.OrderNumber)
                : new PaymentCallbackResult.Recorded(order.OrderNumber, transaction.Status, transaction.AttentionReason);
        }

        logger.LogWarning("Payment {Source} for order {OrderNumber} recorded as {Status}/{Reason}",
            notification.Source, order?.OrderNumber, transaction.Status, transaction.AttentionReason);
        return new PaymentCallbackResult.Recorded(order?.OrderNumber, transaction.Status, transaction.AttentionReason);
    }

    /// <summary>
    /// callback שמתאים להזמנה: הטוקן והסכום שלה. משמש לאישור עסקה שההתאמה כבר קלטה (ואז ההזמנה כבר שולמה).
    /// </summary>
    private static bool MatchesCallback(PaymentNotification notification, Order? order) =>
        order is not null && notification is { Temporary: false, Param2: { } nonce, Amount: { } amount }
        && string.Equals(nonce.Trim(), order.PaymentNonce.ToString("N"), StringComparison.OrdinalIgnoreCase)
        && amount == order.Total;

    /// <summary>סוגר את התראת MissingCallback של עסקה שההתאמה קלטה, כשה-callback שלה הגיע. התנגשות = null.</summary>
    private async Task<PaymentCallbackResult?> ConfirmReconciledAsync(PaymentTransaction reconciled, Order order, CancellationToken ct)
    {
        reconciled.AttentionReason = PaymentAttentionReason.None;
        reconciled.VerifiedAt = DateTime.UtcNow;
        if (!await payments.TrySaveChangesAsync(ct))
        {
            return null;
        }

        dashboardCache.Invalidate();
        logger.LogInformation("Callback confirmed the reconciled payment of order {OrderNumber}", order.OrderNumber);
        return new PaymentCallbackResult.AlreadyProcessed(order.OrderNumber);
    }

    /// <summary>
    /// עסקה מאושרת שנרשמה כלא שייכת להזמנה (לא נמצאה הזמנה, או טוקן לא נכון) אפשר לבדוק שוב, גם אם המנהלת כבר סגרה את
    /// ההתראה (T-45): ייתכן שעדכון בלי פרטי ההזמנה הגיע קודם, וה-callback של ההזמנה מגיע עכשיו.
    /// </summary>
    private static bool CanReopen(PaymentTransaction existing) =>
        existing is
        {
            Status: PaymentTransactionStatus.Approved,
            AttentionReason: PaymentAttentionReason.NoMatchingOrder or PaymentAttentionReason.NonceMismatch,
        };

    /// <summary>
    /// מה קרה בעסקה: לא שייכת להזמנה, טוקן שגוי או חסר, סכום שונה או חסר, עסקה זמנית (לא חויבה), תשלום על הזמנה שבוטלה,
    /// תשלום נוסף על הזמנה ששולמה, או תשלום תקין. החתימה מוכיחה רק שהעדכון יצא מנדרים פלוס (ApiValid גלוי), ולכן ב-callback
    /// הטוקן (Param2) והסכום חובה; בהתאמה (מקור מאומת במפתח ה-API) אין טוקן, ותשלום תקין מסומן MissingCallback.
    /// </summary>
    private static (PaymentTransactionStatus, PaymentAttentionReason) Classify(PaymentNotification notification, Order? order,
        decimal? amount)
    {
        if (order is null)
        {
            return (PaymentTransactionStatus.Approved, PaymentAttentionReason.NoMatchingOrder);
        }

        if (notification.Source == PaymentSource.Callback
            && !string.Equals(notification.Param2?.Trim(), order.PaymentNonce.ToString("N"), StringComparison.OrdinalIgnoreCase))
        {
            return (PaymentTransactionStatus.Approved, PaymentAttentionReason.NonceMismatch);
        }

        if (amount != order.Total)
        {
            return (PaymentTransactionStatus.AmountMismatch, PaymentAttentionReason.AmountMismatch);
        }

        if (notification.Temporary)
        {
            return (PaymentTransactionStatus.Approved, PaymentAttentionReason.TemporaryTransaction);
        }

        return order.Status switch
        {
            OrderStatus.PendingPayment => (PaymentTransactionStatus.Approved,
                notification.Source == PaymentSource.Reconciliation ? PaymentAttentionReason.MissingCallback : PaymentAttentionReason.None),
            OrderStatus.Cancelled => (PaymentTransactionStatus.Approved, PaymentAttentionReason.PaidAfterCancel),
            _ => (PaymentTransactionStatus.Approved, PaymentAttentionReason.DuplicatePayment),
        };
    }

    /// <summary>
    /// ההזמנה עוברת ל-Paid עם Audit; המלאי יורד (לא מתחת ל-0, ומחסור מסמן את העסקה OutOfStock לטיפול, D14);
    /// SalesCount עולה (D22); השדות המחושבים של המוצר מתעדכנים; הפריטים שהוזמנו יוצאים מהסל שממנו נוצרה ההזמנה
    /// (רק הם, לא פריטים שנוספו אחר כך); ושני המיילים נכנסים לתור.
    /// </summary>
    private async Task MarkPaidAsync(Order order, PaymentTransaction transaction, DateTime now, CancellationToken ct)
    {
        order.Status = OrderStatus.Paid;
        order.PaidAt = now;
        order.Installments = transaction.Installments;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            PreviousStatus = OrderStatus.PendingPayment,
            NewStatus = OrderStatus.Paid,
            ChangedAt = now,
            ChangedBy = transaction.Source == PaymentSource.Reconciliation ? ReconciliationActor : CallbackActor,
        });

        // וריאציה שנמחקה בין ההזמנה לתשלום: אי אפשר לספק אותה כמו שהוזמנה, ולכן העסקה מסומנת לטיפול.
        if (order.Items.Any(i => i.VariantId is null))
        {
            transaction.AttentionReason = PaymentAttentionReason.OutOfStock;
        }

        var quantities = order.Items
            .Where(i => i.VariantId is not null)
            .GroupBy(i => i.VariantId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var variants = await payments.GetVariantsForStockAsync(quantities.Keys.ToList(), ct);

        foreach (var variant in variants)
        {
            var quantity = quantities[variant.Id];
            if (variant.Stock is { } stock)
            {
                if (stock < quantity)
                {
                    transaction.AttentionReason = PaymentAttentionReason.OutOfStock;
                }

                variant.Stock = Math.Max(0, stock - quantity);
                RecordStockTaken(order.Items.Where(i => i.VariantId == variant.Id), Math.Min(stock, quantity));
            }

            variant.Product.SalesCount += quantity;
        }

        foreach (var product in variants.Select(v => v.Product).Distinct())
        {
            product.RecalculateFromVariants();
        }

        if (order.CartId is { } cartId && await payments.FindCartAsync(cartId, ct) is { } cart)
        {
            RemoveOrderedLines(cart, order.Items, now);
            // הקופון מומש בהזמנה הזו; הוא לא נשאר בסל להזמנה הבאה (D41).
            if (order.CouponId is not null && cart.CouponId == order.CouponId)
            {
                cart.CouponId = null;
            }
        }

        var options = storeOptions.Value;
        payments.QueueEmail(order.Email, EmailTemplateNames.OrderConfirmation,
            JsonSerializer.Serialize(OrderEmails.Confirmation(order, LeadTime(variants))));
        if (!string.IsNullOrWhiteSpace(options.NotificationEmail))
        {
            payments.QueueEmail(options.NotificationEmail, EmailTemplateNames.StoreNewOrder,
                JsonSerializer.Serialize(OrderEmails.StoreNotification(order, transaction.ApprovalNumber, options.PublicBaseUrl)));
        }
    }

    /// <summary>
    /// מחלק את הכמות שירדה מהמלאי בין שורות ההזמנה של אותה וריאציה, לפי הסדר, כדי שביטול יחזיר למלאי בדיוק אותה.
    /// </summary>
    private static void RecordStockTaken(IEnumerable<OrderItem> items, int taken)
    {
        foreach (var item in items.OrderBy(i => i.Id))
        {
            item.StockTaken = Math.Min(item.Quantity, taken);
            taken -= item.StockTaken;
        }
    }

    /// <summary>
    /// מוריד מהסל את השורות שמהן נוצרה ההזמנה (לפי מזהה השורה, כך שאותה וריאציה עם בחירות אחרות לא נפגעת), עד הכמות
    /// שהוזמנה; שורה שהגיעה ל-0 נמחקת. פריטים שנוספו לסל אחרי ההזמנה נשארים.
    /// </summary>
    private static void RemoveOrderedLines(CartEntity cart, IEnumerable<OrderItem> items, DateTime now)
    {
        foreach (var item in items.Where(i => i.CartItemId is not null))
        {
            var line = cart.Items.FirstOrDefault(l => l.Id == item.CartItemId);
            if (line is null)
            {
                continue;
            }

            line.Quantity -= Math.Min(line.Quantity, item.Quantity);
            if (line.Quantity == 0)
            {
                cart.Items.Remove(line);
            }
        }

        cart.UpdatedAt = now;
    }

    /// <summary>
    /// זמן האספקה של ההזמנה בימי עבודה: מהמינימום הקטן ועד המקסימום הגדול, לפי הווריאציה או המוצר. null כשלא ידוע.
    /// </summary>
    private static string? LeadTime(IReadOnlyList<ProductVariant> variants)
    {
        var ranges = variants
            .Select(v => v.LeadTimeMinDays is not null || v.LeadTimeMaxDays is not null
                ? (Min: v.LeadTimeMinDays, Max: v.LeadTimeMaxDays)
                : (Min: v.Product.LeadTimeMinDays, Max: v.Product.LeadTimeMaxDays))
            .Where(r => r.Min is not null && r.Max is not null)
            .ToList();
        return ranges.Count == 0 ? null : $"{ranges.Min(r => r.Min)}–{ranges.Max(r => r.Max)}";
    }
}
