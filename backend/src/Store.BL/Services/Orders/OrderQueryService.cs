using Store.BL.Domain;
using Store.BL.Dtos.Orders;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Orders;

/// <summary>שליפות הזמנה לצד הלקוח.</summary>
public interface IOrderQueryService
{
    /// <summary>
    /// מצב ההזמנה לעמוד "בעיבוד" / "תודה" לפי הטוקן שבקישור. null כשאין הזמנה כזו, או שהקישור ישן מ-30 יום.
    /// </summary>
    Task<OrderStatusDto?> GetStatusAsync(Guid publicToken, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository.</summary>
public sealed class OrderQueryService(IOrderRepository orders) : IOrderQueryService
{
    /// <summary>הקישור לעמוד ההזמנה עובד 30 יום מהיצירה; לקוחה רשומה רואה את ההזמנות שלה באזור האישי (F20).</summary>
    public static readonly TimeSpan StatusLinkLifetime = TimeSpan.FromDays(30);

    /// <summary>
    /// שאילתה אחת, שכבר מסננת קישור ישן מ-30 יום. המייל מוסתר חלקית, ומספר התשלומים מוצג רק אחרי שהתשלום אושר.
    /// </summary>
    public async Task<OrderStatusDto?> GetStatusAsync(Guid publicToken, CancellationToken ct)
    {
        var row = await orders.GetStatusAsync(publicToken, DateTime.UtcNow - StatusLinkLifetime, ct);
        if (row is null)
        {
            return null;
        }

        var phase = PhaseOf(row.Status, row.PaidAt);
        return new OrderStatusDto(
            row.OrderNumber,
            phase,
            row.CreatedAt,
            row.Subtotal,
            row.DeliveryFee,
            row.Total,
            phase == OrderPhases.Paid ? row.Installments : null,
            MaskEmail(row.Email),
            row.Items.Select(i => new OrderStatusItemDto(i.Name, OrderSnapshot.Describe(i.OptionsSnapshot), i.Quantity, i.LineTotal))
                .ToList(),
            row.Discount,
            row.CouponCode);
    }

    /// <summary>
    /// מה העמוד מציג: הזמנה שבוטלה או הוחזרה = Cancelled, גם אם שולמה קודם (כדי לא להציג "תודה, שולם" על הזמנה
    /// מבוטלת); אחרת Paid כשהתשלום אושר, ו-Processing כל עוד מחכים לו.
    /// </summary>
    public static string PhaseOf(OrderStatus status, DateTime? paidAt) => status switch
    {
        OrderStatus.Cancelled or OrderStatus.Returned => OrderPhases.Cancelled,
        _ when paidAt is not null => OrderPhases.Paid,
        _ => OrderPhases.Processing,
    };

    /// <summary>
    /// "sara@example.com" → "s***@example.com": מספיק כדי שהלקוחה תזהה לאן נשלח האישור. כשלפני ה-@ יש תו אחד,
    /// גם הוא מוסתר, אחרת כל הכתובת הייתה גלויה.
    /// </summary>
    public static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        return at switch
        {
            <= 0 => "***",
            1 => $"***{email[at..]}",
            _ => $"{email[0]}***{email[at..]}",
        };
    }
}
