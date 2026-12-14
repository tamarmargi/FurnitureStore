namespace Store.BL.Dtos.Common;

/// <summary>
/// בסיס לכל בקשה שמחזירה רשימה מדופדפת. כל רשימה מגדירה Validator שיורש מ-PagedQueryValidator עם גודל עמוד מקסימלי משלה.
/// </summary>
public abstract class PagedQuery
{
    public const int DefaultPageSize = 16;
    public const int MaxPage = 10_000;

    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = DefaultPageSize;

    /// <summary>כמה רשומות לדלג עליהן, לפי מספר העמוד וגודלו.</summary>
    public int Skip => (Page - 1) * PageSize;
}
