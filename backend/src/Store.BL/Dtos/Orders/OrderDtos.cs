namespace Store.BL.Dtos.Orders;

/// <summary>
/// טופס הקופה (F16): פרטי המזמין והכתובת להובלה. הסכום לא נשלח מהדפדפן: הוא מחושב בשרת מהסל ונועל בהזמנה (R5).
/// AcceptTerms = אישור התקנון ומדיניות הביטולים, חובה.
/// </summary>
public sealed class CreateOrderRequest
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string City { get; set; } = "";
    public string Street { get; set; } = "";
    public string? Floor { get; set; }
    public bool HasElevator { get; set; }
    public string? DeliveryNotes { get; set; }
    public bool AcceptTerms { get; set; }
}

/// <summary>
/// ההזמנה שנוצרה, ממתינה לתשלום. PublicToken לכתובת עמוד ההזמנה (D15). Payment = הנתונים לשליחה ל-iframe של
/// נדרים פלוס (T-33): הסכום הנעול, Param1 (מספר ההזמנה) ו-Param2 (טוקן חד-פעמי שנבדק ב-callback).
/// </summary>
public sealed record CheckoutDto(int OrderNumber, Guid PublicToken, decimal Total, PaymentRequestDto Payment);

/// <summary>נתוני העסקה ל-iframe: סכום, מזהי ההזמנה, ומספר התשלומים המרבי (עד 12 בכל הזמנה, F17).</summary>
public sealed record PaymentRequestDto(decimal Amount, string Param1, string Param2, int MaxInstallments);
