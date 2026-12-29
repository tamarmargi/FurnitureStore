using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Domain;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Orders;
using Store.BL.Results;
using Store.BL.Services.Cart;
using Store.BL.Services.Payments;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.External.Nedarim;
using Store.DAL.Repositories;

namespace Store.BL.Services.Orders;

/// <summary>מגבלות של הזמנות.</summary>
public static class OrderLimits
{
    /// <summary>עד 12 תשלומים בכל הזמנה, בלי תלות בסכום (F17, D11).</summary>
    public const int MaxInstallments = 12;

    /// <summary>הזמנה שלא שולמה 24 שעות מתבטלת אוטומטית.</summary>
    public static readonly TimeSpan PendingPaymentLifetime = TimeSpan.FromHours(24);
}

/// <summary>יצירת הזמנה מהסל, וביטול הזמנות שלא שולמו.</summary>
public interface IOrderCommandService
{
    /// <summary>
    /// יוצר הזמנה ממתינה לתשלום מהסל של הלקוח, עם סכומים נעולים ו-Snapshot של השורות (R5). הסל לא מתרוקן כאן,
    /// רק אחרי שהתשלום אושר. קלט לא תקין זורק ValidationException.
    /// </summary>
    Task<CreateOrderResult> CreateAsync(CartOwner owner, CreateOrderRequest request, CancellationToken ct);

    /// <summary>מבטל הזמנות שממתינות לתשלום יותר מ-24 שעות. מחזיר כמה בוטלו.</summary>
    Task<int> CancelExpiredPendingAsync(CancellationToken ct);

    /// <summary>
    /// חלון התשלום להזמנה שממתינה לתשלום, לפי הטוקן שבקישור (D15): העסקה שכבר נפתחה לה, או עסקה חדשה בנדרים פלוס
    /// כשהפתיחה בקופה נכשלה.
    /// </summary>
    Task<OpenPaymentResult> OpenPaymentAsync(Guid publicToken, CancellationToken ct);
}

/// <summary>מימוש מעל הסל (המחיר מחושב שם, R4) וה-Repository של ההזמנות.</summary>
public sealed class OrderCommandService(
    ICartQueryService cartQuery,
    ICartRepository carts,
    IOrderRepository orders,
    ICouponRepository coupons,
    INedarimClient nedarim,
    IOptions<NedarimPaymentOptions> paymentOptions,
    IOptions<StoreOptions> storeOptions,
    IValidator<CreateOrderRequest> validator,
    ILogger<OrderCommandService> logger) : IOrderCommandService
{
    public const string CheckoutActor = "checkout";
    public const string ExpiryActor = "system:pending-expiry";
    private const int ExpiryBatchSize = 100;
    private const int MaxAttempts = 3;

    // עברית קריאה ב-JSON של ה-Snapshot, במקום \u05XX.
    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>
    /// הסל מחושב מחדש עכשיו, באותו חישוב שהלקוח ראה (R4), והסכומים ממנו ננעלים בהזמנה. מלאי לא מורד כאן:
    /// הוא נבדק ומורד ב-callback של התשלום (T-34, D14). בלוג רק מספר ההזמנה, בלי פרטי הלקוח.
    /// סל שהתאחד בבקשה הזו עם פריטים מהחשבון: ההזמנה לא נוצרת, כדי שהלקוח יראה קודם את הסל.
    /// </summary>
    public async Task<CreateOrderResult> CreateAsync(CartOwner owner, CreateOrderRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (await TryCreateAsync(owner, request, ct) is { } result)
            {
                return result;
            }
        }

        return new CreateOrderResult.Conflict();
    }

    /// <summary>
    /// ניסיון אחד. באותה שמירה: ההזמנה החדשה, ביטול ההזמנות שעוד ממתינות לתשלום מאותו סל (לחיצה כפולה או חזרה
    /// אחורה, כדי שלא יהיו שתי הזמנות לתשלום), ועדכון הסל. עדכון הסל בודק את ה-RowVersion שלו, ולכן שתי בקשות
    /// במקביל לא יוצרות שתי הזמנות ממתינות: השנייה נכשלת, מנסה שוב, ומבטלת את מה שהראשונה יצרה. null = התנגשות.
    /// קופון (D41): השימוש נספר כבר עכשיו, באותה שמירה (RowVersion של הקופון: שתי הזמנות במקביל על השימוש האחרון — אחת
    /// נכשלת, מנסה שוב ורואה שהקופון נוצל); הזמנה ממתינה שמוחלפת מחזירה את השימוש שלה.
    /// </summary>
    private async Task<CreateOrderResult?> TryCreateAsync(CartOwner owner, CreateOrderRequest request, CancellationToken ct)
    {
        var cart = await cartQuery.GetAsync(owner, ct);
        if (cart.Lines.Count == 0)
        {
            return new CreateOrderResult.EmptyCart();
        }

        if (owner.MergedJustNow)
        {
            return new CreateOrderResult.CartChanged(cart);
        }

        if (!cart.CanCheckout)
        {
            return new CreateOrderResult.CartNotReady(cart);
        }

        var cartEntity = owner.UserId is { } userId
            ? await carts.FindByUserAsync(userId, ct)
            : await carts.FindByGuestTokenAsync(owner.GuestToken!.Value, ct);
        if (cartEntity is null)
        {
            // הסל נמחק בין החישוב לטעינה (ריקון במקביל).
            return new CreateOrderResult.EmptyCart();
        }

        var now = DateTime.UtcNow;
        var replaced = await orders.GetPendingByCartAsync(cartEntity.Id, ct);
        foreach (var previous in replaced)
        {
            Cancel(previous, now, CheckoutActor, "הוחלפה בהזמנה חדשה מאותו סל.");
        }

        Coupon? coupon = null;
        if (cart.Coupon is { Issue: null })
        {
            coupon = (await coupons.FindTrackedAsync([cartEntity.CouponId ?? 0], ct)).SingleOrDefault();
            if (coupon is not null && coupon.Code != cart.Coupon.Code)
            {
                // הקופון בסל הוחלף בין חישוב הסל לטעינתו (לשונית אחרת): מחשבים מחדש, כדי שההנחה והקוד יתאימו.
                coupons.ClearTracking();
                return null;
            }

            if (coupon is null || coupon.UsageLimit is { } limit && coupon.UsedCount >= limit)
            {
                // הקופון נמחק או נוצל מאז שהסל חושב: מציגים את הסל המעודכן, עם הסיבה.
                return new CreateOrderResult.CartNotReady(await cartQuery.GetAsync(owner, ct));
            }

            coupon.UsedCount++;
        }

        cartEntity.UpdatedAt = now;
        var order = new Order
        {
            UserId = owner.UserId,
            CartId = cartEntity.Id,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Phone = PhoneNumbers.Normalize(request.Phone)!,
            Email = request.Email.Trim(),
            City = request.City.Trim(),
            Street = request.Street.Trim(),
            Floor = Blank(request.Floor),
            HasElevator = request.HasElevator,
            DeliveryNotes = Blank(request.DeliveryNotes),
            TermsAcceptedAt = now,
            Subtotal = cart.Subtotal,
            Discount = cart.Discount,
            CouponId = coupon?.Id,
            CouponCode = coupon?.Code,
            DeliveryFee = cart.DeliveryTotal,
            Total = cart.Total,
            Status = OrderStatus.PendingPayment,
            Items = cart.Lines.Select(ToOrderItem).ToList(),
            StatusHistory =
            [
                new OrderStatusHistory
                {
                    PreviousStatus = null,
                    NewStatus = OrderStatus.PendingPayment,
                    ChangedAt = now,
                    ChangedBy = CheckoutActor,
                },
            ],
        };

        orders.Add(order);
        if (!await orders.TrySaveChangesAsync(ct))
        {
            return null;
        }

        logger.LogInformation("Order {OrderNumber} created, pending payment; {Replaced} earlier pending orders cancelled",
            order.OrderNumber, replaced.Count);

        var payment = (await OpenPaymentAsync(order, ct)).Payment ?? new PaymentRequestDto(null, OrderLimits.MaxInstallments);
        return new CreateOrderResult.Created(new CheckoutDto(order.OrderNumber, order.PublicToken, order.Total, payment));
    }

    /// <summary>
    /// העסקה שכבר נפתחה להזמנה, או פתיחה חדשה. שתי פתיחות במקביל לאותה הזמנה: השמירה השנייה נכשלת ב-RowVersion,
    /// וחוזרת העסקה שהראשונה שמרה.
    /// </summary>
    public async Task<OpenPaymentResult> OpenPaymentAsync(Guid publicToken, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var order = await orders.FindByPublicTokenAsync(publicToken, ct);
            if (order is null)
            {
                return new OpenPaymentResult.NotFound();
            }

            if (order.Status != OrderStatus.PendingPayment)
            {
                return new OpenPaymentResult.NotPending();
            }

            if (order.PaymentTransactionId is { } existingId && order.PaymentKey is { } existingKey)
            {
                return new OpenPaymentResult.Opened(Payment(existingId, existingKey));
            }

            var (payment, saved) = await OpenPaymentAsync(order, ct);
            if (saved)
            {
                return payment is null ? new OpenPaymentResult.Unavailable() : new OpenPaymentResult.Opened(payment);
            }
        }

        return new OpenPaymentResult.Unavailable();
    }

    /// <summary>
    /// פותח בנדרים פלוס עסקה בסכום הנעול של ההזמנה (שיטה 3, עסקה מהשרת, D82) ושומר את המזהה והמפתח בהזמנה. Payment
    /// null = אין פרטי חיבור או שנדרים פלוס לא זמינה (ההזמנה נשמרת בכל מקרה, והלקוח יכול לנסות שוב); Saved false =
    /// ההזמנה השתנתה במקביל (פתיחה נוספת), והקורא טוען אותה מחדש.
    /// </summary>
    private async Task<(PaymentRequestDto? Payment, bool Saved)> OpenPaymentAsync(Order order, CancellationToken ct)
    {
        if (!nedarim.CanCreateTransactions)
        {
            logger.LogWarning("Order {OrderNumber}: Nedarim Plus is not configured, the payment window is not available",
                order.OrderNumber);
            return (null, true);
        }

        var options = paymentOptions.Value;
        var callbackBase = string.IsNullOrWhiteSpace(options.CallbackBaseUrl) ? storeOptions.Value.PublicBaseUrl : options.CallbackBaseUrl;
        // נדרים פלוס שולחת רק לכתובת https; בפיתוח (localhost) אין callback, והתשלום נקלט רק בהתאמה מול ההיסטוריה.
        var callbackUrl = callbackBase.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            // נדרים פלוס מחליפה את [ID] במזהה העסקה, וכך כל callback (גם של ניסיון שנכשל) מגיע עם העסקה שלו.
            ? $"{callbackBase.TrimEnd('/')}/api/payments/nedarim/callback?created=[ID]"
            : "";
        var result = await nedarim.CreateTransactionAsync(new NedarimCreateRequest(
            order.Total,
            order.FirstName,
            order.LastName,
            order.Phone,
            order.Email,
            order.Floor is { } floor ? $"{order.Street}, קומה {floor}" : order.Street,
            order.City,
            $"הזמנה {order.OrderNumber.ToString(CultureInfo.InvariantCulture)}",
            order.PaymentNonce.ToString("N"),
            callbackUrl,
            options.CallbackMailError,
            $"{order.OrderNumber.ToString(CultureInfo.InvariantCulture)}-{Guid.NewGuid():N}"), ct);
        if (result is not NedarimCreateResult.Created created)
        {
            logger.LogWarning("Order {OrderNumber}: the payment could not be opened in Nedarim Plus", order.OrderNumber);
            return (null, true);
        }

        order.PaymentTransactionId = created.TransactionId;
        order.PaymentKey = created.Key;
        order.UpdatedAt = DateTime.UtcNow;
        return await orders.TrySaveChangesAsync(ct) ? (Payment(created.TransactionId, created.Key), true) : (null, false);
    }

    /// <summary>
    /// כתובת חלון התשלום: העסקה (מזהה ומפתח), בורר תשלומים עד 12, וטקסט הכפתור. אמצעי התשלום (כרטיס, ארנקים, ביט)
    /// הם מה שהמוסד מחובר אליו בנדרים פלוס.
    /// </summary>
    private PaymentRequestDto Payment(string transactionId, string key)
    {
        var options = paymentOptions.Value;
        var query = string.Join('&',
            "language=he",
            $"TransactionId={Uri.EscapeDataString(transactionId)}",
            $"Key={Uri.EscapeDataString(key)}",
            $"MaxPayments={OrderLimits.MaxInstallments.ToString(CultureInfo.InvariantCulture)}",
            $"ButtonText={Uri.EscapeDataString(options.ButtonText)}");
        var separator = options.IframeUrl.Contains('?') ? '&' : '?';
        return new PaymentRequestDto($"{options.IframeUrl}{separator}{query}", OrderLimits.MaxInstallments);
    }

    /// <summary>
    /// במנות של 100, הישנות קודם. כל הזמנה מקבלת סטטוס "בוטלה" ורשומת Audit. הזמנה ששולמה באותו רגע (callback
    /// מקביל) גורמת להתנגשות RowVersion: המנה נטענת מחדש, וההזמנה ששולמה כבר לא בה. אחרי 3 התנגשויות הסבב נעצר,
    /// והסבב הבא ממשיך. תשלום שמגיע אחרי הביטול מסומן לטיפול המנהלת (D14).
    /// </summary>
    public async Task<int> CancelExpiredPendingAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow - OrderLimits.PendingPaymentLifetime;
        // הזמנה שנפתח לה חלון תשלום מחכה עוד סבב התאמה (וחלון ההמתנה שלו) לפני ביטול: אולי שולמה וה-callback אבד.
        var openedCutoff = cutoff - paymentOptions.Value.ReconcileInterval - PaymentReconciliationService.CallbackGrace
                           - TimeSpan.FromMinutes(15);
        var cancelled = 0;
        var conflicts = 0;

        while (conflicts < MaxAttempts)
        {
            var batch = await orders.GetPendingCreatedBeforeAsync(cutoff, openedCutoff, ExpiryBatchSize, ct);
            if (batch.Count == 0)
            {
                break;
            }

            var now = DateTime.UtcNow;
            foreach (var order in batch)
            {
                Cancel(order, now, ExpiryActor, "לא שולמה תוך 24 שעות.");
            }

            if (!await orders.TrySaveChangesAsync(ct))
            {
                conflicts++;
                continue;
            }

            cancelled += batch.Count;
            if (batch.Count < ExpiryBatchSize)
            {
                break;
            }
        }

        if (conflicts == MaxAttempts)
        {
            logger.LogWarning("Pending order expiry kept conflicting; the next run will continue");
        }

        if (cancelled > 0)
        {
            logger.LogInformation("Cancelled {Count} orders not paid within 24 hours", cancelled);
        }

        return cancelled;
    }

    /// <summary>מבטל הזמנה שממתינה לתשלום, עם רשומת Audit באותה שמירה.</summary>
    private static void Cancel(Order order, DateTime now, string actor, string note)
    {
        OrderCoupons.Release(order);
        order.Status = OrderStatus.Cancelled;
        order.CancelledAt = now;
        order.StatusHistory.Add(new OrderStatusHistory
        {
            PreviousStatus = OrderStatus.PendingPayment,
            NewStatus = OrderStatus.Cancelled,
            ChangedAt = now,
            ChangedBy = actor,
            Note = note,
        });
    }

    /// <summary>שורת הזמנה מהשורה המחושבת בסל: שם, מק"ט, הבחירות כ-JSON, והמחירים שננעלו.</summary>
    private static OrderItem ToOrderItem(CartLineDto line) => new()
    {
        ProductId = line.ProductId,
        VariantId = line.VariantId,
        NameSnapshot = line.ProductName,
        SkuSnapshot = line.Sku,
        OptionsSnapshot = JsonSerializer.Serialize(new { line.Choices, line.Addons }, SnapshotJson),
        UnitPrice = line.UnitPrice,
        UnitDeliveryFee = line.DeliveryFee / line.Quantity,
        Quantity = line.Quantity,
        LineTotal = line.LineTotal,
        CartItemId = line.Id,
    };

    /// <summary>טקסט רשות: null כשהוא ריק, אחרת בלי רווחים בקצוות.</summary>
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>החזרת שימוש בקופון כשהזמנה מתבטלת לפני תשלום (D41).</summary>
internal static class OrderCoupons
{
    /// <summary>
    /// הזמנה שממתינה לתשלום ומתבטלת (פג תוקף, הוחלפה, או בוטלה בניהול) מחזירה את השימוש בקופון, כדי שהמכסה תשקף רק
    /// הזמנות אמיתיות. הזמנה ששולמה ובוטלה אחר כך לא מחזירה: הקופון כבר מומש. דורש שהקופון נטען עם ההזמנה.
    /// </summary>
    public static void Release(Order order)
    {
        if (order.Status == OrderStatus.PendingPayment && order.Coupon is { } coupon)
        {
            coupon.UsedCount = Math.Max(0, coupon.UsedCount - 1);
        }
    }
}
