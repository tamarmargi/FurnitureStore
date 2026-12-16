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
using Store.DAL.External.Nedarim;
using Store.DAL.Repositories;
using CartEntity = Store.DAL.Entities.Cart;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.BL.Services.Payments;

/// <summary>טיפול ב-callback של תשלום מנדרים פלוס (R5, D14). רק כאן הזמנה מסומנת כשולמה.</summary>
public interface IPaymentCallbackService
{
    /// <summary>
    /// מאמת את העסקה מול נדרים פלוס, רושם אותה, ואם הכול תואם מסמן את ההזמנה כשולמה. callback כפול לא משנה דבר.
    /// עסקה שלא אומתה לא נרשמת, ונדרים פלוס מתבקשת לשלוח שוב.
    /// מזהה עסקה חסר או ארוך מדי זורק ValidationException.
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
    INedarimClient nedarim,
    ICatalogCache catalogCache,
    IDashboardCache dashboardCache,
    IOptions<StoreOptions> storeOptions,
    ILogger<PaymentCallbackService> logger) : IPaymentCallbackService
{
    public const string CallbackActor = "system:nedarim-callback";
    private const int MaxAttempts = 3;
    private const int MaxTransactionIdLength = 100;

    /// <summary>בודק את מזהה העסקה, ומנסה עד 3 פעמים כשיש התנגשות.</summary>
    public async Task<PaymentCallbackResult> HandleAsync(PaymentNotification notification, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(notification.TransactionId) || notification.TransactionId.Length > MaxTransactionIdLength)
        {
            throw new ValidationException(nameof(PaymentNotification.TransactionId), "מזהה העסקה חסר או לא תקין.");
        }

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (await TryHandleAsync(notification, ct) is { } result)
            {
                return result;
            }
        }

        logger.LogWarning("Payment callback kept conflicting with concurrent changes; the provider will retry");
        return new PaymentCallbackResult.Busy();
    }

    /// <summary>
    /// ניסיון אחד. הסדר: כפילות → אימות מול נדרים פלוס → הזמנה לפי Param1 → טוקן (Param2) → סכום → סטטוס ההזמנה.
    /// עסקה שלא אומתה לא נשמרת בכלל (נדרים פלוס תשלח שוב), כדי שתשלום אמיתי לא יינעל. כל חריגה אחרת נשמרת כעסקה
    /// עם סיבה לטיפול, ולא נזרקת (D14). null = התנגשות.
    /// </summary>
    private async Task<PaymentCallbackResult?> TryHandleAsync(PaymentNotification notification, CancellationToken ct)
    {
        var transactionId = notification.TransactionId.Trim();
        var existing = await payments.FindTransactionAsync(transactionId, ct);
        if (existing is not null && !CanReopen(existing))
        {
            return new PaymentCallbackResult.AlreadyProcessed();
        }

        var verified = await nedarim.GetTransactionAsync(transactionId, ct);
        if (verified is null)
        {
            logger.LogWarning("Payment callback could not be verified with the provider; asking it to retry");
            return new PaymentCallbackResult.Unverified();
        }

        var now = DateTime.UtcNow;
        var orderNumber = ParseOrderNumber(verified.Param1 ?? notification.Param1);
        var order = orderNumber is { } number ? await payments.FindOrderByNumberAsync(number, ct) : null;
        var (status, reason) = Classify(verified, order, notification);

        PaymentTransaction transaction;
        if (existing is not null)
        {
            // עסקה שנרשמה קודם כלא שייכת להזמנה: רק callback שמתאים עכשיו להזמנה מחליף אותה.
            if (reason is PaymentAttentionReason.NoMatchingOrder or PaymentAttentionReason.NonceMismatch)
            {
                return new PaymentCallbackResult.AlreadyProcessed();
            }

            // גם אם המנהלת כבר סגרה את ההתראה: הכסף התקבל על הזמנה אמיתית, ולכן הסגירה הקודמת כבר לא רלוונטית.
            transaction = existing;
            transaction.ResolvedAt = null;
            transaction.ResolvedBy = null;
            transaction.ResolutionNote = null;
        }
        else
        {
            transaction = new PaymentTransaction { ProviderTransactionId = transactionId, Source = PaymentSource.Callback };
            payments.AddTransaction(transaction);
        }

        transaction.OrderId = order?.Id;
        transaction.Amount = verified.Amount;
        transaction.Installments = Math.Clamp(verified.Installments, 1, OrderLimits.MaxInstallments);
        transaction.ApprovalNumber = verified.ApprovalNumber;
        transaction.ReceivedAt = now;
        transaction.VerifiedAt = now;
        transaction.RawPayload = notification.RawPayload;
        transaction.Status = status;
        transaction.AttentionReason = reason;

        var paid = status == PaymentTransactionStatus.Approved && reason == PaymentAttentionReason.None;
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
            logger.LogInformation("Order {OrderNumber} paid", order!.OrderNumber);
            return new PaymentCallbackResult.Paid(order.OrderNumber);
        }

        logger.LogWarning("Payment callback for order {OrderNumber} recorded as {Status}/{Reason}",
            order?.OrderNumber, transaction.Status, transaction.AttentionReason);
        return new PaymentCallbackResult.Recorded(transaction.Status, transaction.AttentionReason);
    }

    /// <summary>
    /// עסקה מאושרת שנרשמה כלא שייכת להזמנה (מספר הזמנה או טוקן לא נכונים) אפשר לבדוק שוב, גם אם המנהלת כבר סגרה את
    /// ההתראה (T-45): ייתכן שמישהו שלח קודם callback מזויף עם אותו מזהה עסקה, וה-callback האמיתי מגיע עכשיו.
    /// </summary>
    private static bool CanReopen(PaymentTransaction existing) =>
        existing is
        {
            Status: PaymentTransactionStatus.Approved,
            AttentionReason: PaymentAttentionReason.NoMatchingOrder or PaymentAttentionReason.NonceMismatch,
        };

    /// <summary>
    /// מה קרה בעסקה המאומתת: נדחתה, לא שייכת להזמנה, טוקן שגוי, סכום שונה, תשלום על הזמנה שבוטלה, תשלום נוסף על
    /// הזמנה ששולמה, או תשלום תקין (Approved בלי סיבה). כל מה שאינו תקין או נדחה מקבל סיבה, ולכן מופיע למנהלת.
    /// </summary>
    private static (PaymentTransactionStatus, PaymentAttentionReason) Classify(NedarimTransaction verified, Order? order,
        PaymentNotification notification)
    {
        if (!verified.IsApproved)
        {
            return (PaymentTransactionStatus.Rejected, PaymentAttentionReason.None);
        }

        if (order is null)
        {
            return (PaymentTransactionStatus.Approved, PaymentAttentionReason.NoMatchingOrder);
        }

        var nonce = verified.Param2 ?? notification.Param2;
        if (!string.Equals(nonce?.Trim(), order.PaymentNonce.ToString("N"), StringComparison.OrdinalIgnoreCase))
        {
            return (PaymentTransactionStatus.Approved, PaymentAttentionReason.NonceMismatch);
        }

        if (verified.Amount != order.Total)
        {
            return (PaymentTransactionStatus.AmountMismatch, PaymentAttentionReason.AmountMismatch);
        }

        return order.Status switch
        {
            OrderStatus.PendingPayment => (PaymentTransactionStatus.Approved, PaymentAttentionReason.None),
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
            ChangedBy = CallbackActor,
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

    /// <summary>מספר ההזמנה מ-Param1, או null כשאינו מספר.</summary>
    private static int? ParseOrderNumber(string? param1) =>
        int.TryParse(param1?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
