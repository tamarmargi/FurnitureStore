namespace Store.BL.Dtos.Orders;

/// <summary>
/// עמוד "ההזמנה בעיבוד" / "תודה" (F18), לפי הטוקן הסודי שבקישור (D15). סיכום בלי פרטים אישיים: בלי שם, כתובת
/// וטלפון, והמייל חלקי. Phase קובע מה העמוד מציג, והוא חלק מחוזה ה-API (לא שם הסטטוס הפנימי):
/// Processing = מחכים לאישור התשלום (הדפדפן שואל שוב); Paid = התשלום אושר ב-callback ("תודה, שולם");
/// Cancelled = ההזמנה בוטלה או הוחזרה (הדפדפן מפסיק לשאול). Installments מוצג רק כש-Phase = Paid. Discount = הנחת הקופון, CouponCode = הקוד שלו.
/// </summary>
public sealed record OrderStatusDto(
    int OrderNumber,
    string Phase,
    DateTime CreatedAt,
    decimal Subtotal,
    decimal DeliveryFee,
    decimal Total,
    int? Installments,
    string MaskedEmail,
    IReadOnlyList<OrderStatusItemDto> Items,
    decimal Discount = 0,
    string? CouponCode = null);

/// <summary>פריט בהזמנה: שם, הבחירות, כמות וסכום, כפי שנשמרו בזמן ההזמנה.</summary>
public sealed record OrderStatusItemDto(string Name, string Options, int Quantity, decimal LineTotal);

/// <summary>הערכים של OrderStatusDto.Phase.</summary>
public static class OrderPhases
{
    public const string Processing = "Processing";
    public const string Paid = "Paid";
    public const string Cancelled = "Cancelled";
}
