namespace Store.DAL.Entities;

/// <summary>
/// הזמנה. הסכומים ננעלים ביצירה ולא משתנים אחר כך, גם אם המחירים בקטלוג משתנים.
/// OrderNumber מוצג ללקוח ולמנהלת; PublicToken משמש בכתובות ציבוריות, כדי שאי אפשר יהיה לנחש הזמנה של מישהו אחר (D15).
/// </summary>
public class Order : ITimestamped
{
    public int Id { get; set; }
    public int OrderNumber { get; set; }
    public Guid PublicToken { get; set; } = Guid.NewGuid();
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    /// <summary>
    /// הסל שממנו נוצרה ההזמנה. הסל מתרוקן רק אחרי שהתשלום אושר (ב-callback, T-34). בלי מפתח זר: הסל יכול להימחק
    /// לפני כן (ניקוי סלי אורח), וההזמנה לא תלויה בו.
    /// </summary>
    public int? CartId { get; set; }

    // פרטי המזמין והכתובת להובלה (F16).
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    /// <summary>ספרות בלבד, כדי שחיפוש לפי טלפון יעבוד בלי תלות במקפים.</summary>
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string City { get; set; } = "";
    public string Street { get; set; } = "";
    public string? Floor { get; set; }
    public bool HasElevator { get; set; }
    public string? DeliveryNotes { get; set; }
    /// <summary>מתי הלקוח אישר את התקנון ומדיניות הביטולים בקופה.</summary>
    public DateTime TermsAcceptedAt { get; set; }

    // סכומים שננעלו ביצירה (R5).
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal Total { get; set; }
    public int Installments { get; set; } = 1;
    public int? CouponId { get; set; }
    public Coupon? Coupon { get; set; }
    public string? CouponCode { get; set; }

    public OrderStatus Status { get; set; }
    /// <summary>טוקן חד-פעמי שנשלח לנדרים פלוס ב-Param2 ונבדק ב-callback.</summary>
    public Guid PaymentNonce { get; set; } = Guid.NewGuid();
    /// <summary>
    /// העסקה שנפתחה בנדרים פלוס לחלון התשלום (CreateTransaction, D82): המזהה חוזר ב-callback ומזהה את ההזמנה, והמפתח
    /// נשלח לחלון עם המזהה. null = עוד לא נפתחה (נדרים פלוס לא הייתה זמינה), והלקוח יכול לנסות שוב.
    /// </summary>
    public string? PaymentTransactionId { get; set; }
    public string? PaymentKey { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    // החזר כספי בביטול או בהחזרה של הזמנה ששולמה. ההחזר עצמו מבוצע בנדרים פלוס, וכאן רק מתועד (D31). כל שינוי בסכום
    // נרשם גם ביומן ההחזרים (Refunds), שלפיו מחושב המחזור החודשי (D32). RefundedAt = מתי הסכום השתנה לאחרונה.
    public decimal? RefundedAmount { get; set; }
    public decimal? CancellationFee { get; set; }
    public DateTime? RefundedAt { get; set; }

    // הובלה שתואמה בטלפון (F29).
    public DateOnly? DeliveryDate { get; set; }
    public string? DeliveryWindow { get; set; }
    public string? InternalNotes { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<OrderItem> Items { get; set; } = [];
    public List<OrderStatusHistory> StatusHistory { get; set; } = [];
    public List<OrderRefundEntry> Refunds { get; set; } = [];
    public List<PaymentTransaction> Payments { get; set; } = [];
}
