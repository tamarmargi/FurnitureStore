namespace Store.DAL.Entities;

/// <summary>
/// עסקה מנדרים פלוס (F34). UNIQUE על ProviderTransactionId מבטיח ש-callback כפול לא יירשם פעמיים.
/// עסקה שדורשת טיפול (AttentionReason שונה מ-None) נשמרת תמיד ומוצגת למנהלת, כדי שכסף לא ילך לאיבוד (D14).
/// </summary>
public class PaymentTransaction
{
    public int Id { get; set; }
    /// <summary>null כשההתאמה היומית מצאה עסקה שאין לה הזמנה.</summary>
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public string ProviderTransactionId { get; set; } = "";
    public decimal Amount { get; set; }
    public int Installments { get; set; }
    public string? ApprovalNumber { get; set; }
    public PaymentTransactionStatus Status { get; set; }
    public PaymentSource Source { get; set; }
    public PaymentAttentionReason AttentionReason { get; set; }
    public DateTime ReceivedAt { get; set; }
    /// <summary>מתי השרת אימת את העסקה מול נדרים פלוס.</summary>
    public DateTime? VerifiedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
    public string? ResolutionNote { get; set; }
    /// <summary>התשובה המקורית מנדרים פלוס, בלי נתוני כרטיס.</summary>
    public string? RawPayload { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
