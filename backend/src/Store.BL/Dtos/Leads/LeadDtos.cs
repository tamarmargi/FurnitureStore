namespace Store.BL.Dtos.Leads;

/// <summary>סוגי הפניות בחוזה ה-API.</summary>
public static class LeadTypes
{
    /// <summary>"יש לך שאלה על הדגם?" בעמוד מוצר (F10).</summary>
    public const string Question = "question";

    /// <summary>"קבלו הצעת מחיר" במוצר בייצור אישי (F11).</summary>
    public const string Quote = "quote";

    /// <summary>צור קשר, למשל בעמוד אולם התצוגה (F23).</summary>
    public const string Contact = "contact";
}

/// <summary>
/// פנייה מהאתר. שם, טלפון ואישור יצירת קשר (תיבה שלא מסומנת מראש) תמיד חובה. שאלה: מוצר ושאלה. הצעת מחיר: מוצר ועיר,
/// ומידות והערות רשות. צור קשר: הודעה, בלי מוצר. Options = הבחירות בעמוד המוצר (למשל "צבע": "אפור"), לתצוגה במייל.
/// TurnstileToken = הטוקן מהווידג'ט של Cloudflare (F39).
/// </summary>
public sealed record CreateLeadRequest
{
    public string Type { get; init; } = "";
    public int? ProductId { get; init; }
    public Dictionary<string, string>? Options { get; init; }
    public string Name { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? Message { get; init; }
    public string? City { get; init; }
    public string? DesiredDimensions { get; init; }
    public bool Consent { get; init; }
    public string? TurnstileToken { get; init; }
}
