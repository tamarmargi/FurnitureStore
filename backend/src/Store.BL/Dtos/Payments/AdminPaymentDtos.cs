using Store.BL.Dtos.Common;

namespace Store.BL.Dtos.Payments;

/// <summary>
/// פרמטרי רשימת התשלומים לטיפול (F34), מה-Query String: <c>?state=open&amp;page=1</c>. state = open (ברירת מחדל),
/// resolved או all. הרשימה כוללת רק עסקאות שהייתה להן סיבה לטיפול, עם הזמנה או בלי.
/// </summary>
public sealed class AdminPaymentQueryParameters : PagedQuery
{
    public const int MaxPageSize = 100;
    public const int DefaultAdminPageSize = 25;

    /// <summary>ברירת מחדל של 25 עסקאות בעמוד.</summary>
    public AdminPaymentQueryParameters() => PageSize = DefaultAdminPageSize;

    public string? State { get; set; }
}

/// <summary>
/// סגירת התראה על עסקה. RowVersion = כפי שהתקבל ברשימה או במסך ההזמנה. Note = מה נעשה (רשות), למשל "הוחזר בנדרים פלוס".
/// </summary>
public sealed record ResolvePaymentRequest(string RowVersion, string? Note);
