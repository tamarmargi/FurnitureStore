namespace Store.DAL.Entities;

/// <summary>
/// פנייה מהאתר: שאלה על מוצר (F10), הצעת מחיר (F11) או צור קשר. ConsentAt נשמר תמיד, כי ההסכמה חובה (תיקון 13).
/// פנייה חשודה לא נחסמת, אלא מסומנת IsSpam (F39).
/// </summary>
public class Lead : ITimestamped
{
    public int Id { get; set; }
    public LeadType Type { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    /// <summary>JSON של הצבע או המידה שנבחרו בעמוד המוצר.</summary>
    public string? OptionsSnapshot { get; set; }
    public string Name { get; set; } = "";
    /// <summary>השם באותיות גדולות (ToUpperInvariant), לחיפוש בניהול בלי להישען על Collation (D66).</summary>
    public string NormalizedName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string? Message { get; set; }
    /// <summary>עיר, בבקשת הצעת מחיר (F11).</summary>
    public string? City { get; set; }
    /// <summary>המידות שהלקוח רוצה, בבקשת הצעת מחיר (F11), כפי שהקליד.</summary>
    public string? DesiredDimensions { get; set; }
    public DateTime ConsentAt { get; set; }
    public LeadStatus Status { get; set; }
    public bool IsSpam { get; set; }
    /// <summary>הערה פנימית של המנהלת (F31, D66), לא מוצגת ללקוח.</summary>
    public string? InternalNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<LeadStatusHistory> StatusHistory { get; set; } = [];
}
