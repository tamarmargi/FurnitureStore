namespace Store.DAL.Entities;

/// <summary>
/// שורה ביומן ההחזרים של הזמנה (D32): כל שינוי בסכום ההחזר נרשם כאן כהפרש (יכול להיות שלילי בתיקון כלפי מטה), עם
/// התאריך ומי רשם. המחזור בלוח הבקרה מסכם לפי התאריך של כל שורה, כך שתיקון בחודש מאוחר לא משנה חודשים קודמים.
/// Order.RefundedAmount = סכום כל השורות.
/// </summary>
public class OrderRefundEntry
{
    public long Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public decimal Amount { get; set; }
    public DateTime RecordedAt { get; set; }
    /// <summary>שם המשתמש של המנהלת שרשמה את ההחזר.</summary>
    public string RecordedBy { get; set; } = "";
}
