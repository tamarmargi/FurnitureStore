using Store.BL.Dtos.Common;

namespace Store.BL.Dtos.Leads;

/// <summary>
/// פרמטרי רשימת הפניות בניהול (F31, D66): <c>?status=new&amp;type=quote&amp;spam=false&amp;q=050&amp;page=1</c>. Q = ספרות
/// (תחילת הטלפון) או טקסט (חלק מהשם).
/// </summary>
public sealed class AdminLeadQueryParameters : PagedQuery
{
    public const int MaxPageSize = 100;

    /// <summary>new, inProgress או closed. בלי ערך: הכול.</summary>
    public string? Status { get; set; }

    /// <summary>question, quote או contact. בלי ערך: הכול.</summary>
    public string? Type { get; set; }

    /// <summary>true = רק חשודות כספאם, false = רק שאינן. בלי ערך: הכול.</summary>
    public bool? Spam { get; set; }

    public string? Q { get; set; }
}

/// <summary>
/// פנייה ברשימה בניהול. Type = Question, Quote או Contact; Status = New, InProgress או Closed. MessageStart = תחילת
/// ההודעה (עד 120 תווים). HasNote = יש הערה פנימית. Email = לפנייה בלי טלפון (D71).
/// </summary>
public sealed record AdminLeadListItemDto(
    int Id,
    string Type,
    string Status,
    string Name,
    string Phone,
    string? Email,
    int? ProductId,
    string? ProductName,
    string? City,
    string? MessageStart,
    bool IsSpam,
    bool HasNote,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string RowVersion);

/// <summary>שינוי סטטוס בהיסטוריה. PreviousStatus = null ביצירה. ChangedBy = "website" או שם המנהלת.</summary>
public sealed record AdminLeadHistoryDto(string? PreviousStatus, string NewStatus, DateTime ChangedAt, string ChangedBy);

/// <summary>
/// פנייה מלאה בניהול. Options = הבחירות בעמוד המוצר (למשל "צבע": "אפור"). ProductSlug = לקישור למוצר באתר (null כשהמוצר
/// נמחק). ConsentAt = מתי הלקוח אישר יצירת קשר.
/// </summary>
public sealed record AdminLeadDto(
    int Id,
    string Type,
    string Status,
    string Name,
    string Phone,
    string? Email,
    int? ProductId,
    string? ProductName,
    string? ProductSlug,
    IReadOnlyDictionary<string, string> Options,
    string? Message,
    string? City,
    string? DesiredDimensions,
    DateTime ConsentAt,
    bool IsSpam,
    string? InternalNote,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<AdminLeadHistoryDto> History,
    string RowVersion);

/// <summary>
/// עדכון פנייה: סטטוס (New, InProgress, Closed), חשודה כספאם או לא, והערה פנימית (ריקה = בלי הערה). RowVersion חובה.
/// שינוי סטטוס נרשם בהיסטוריה.
/// </summary>
public sealed record UpdateLeadRequest(string? Status, bool? IsSpam, string? InternalNote, string? RowVersion);
