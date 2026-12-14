namespace Store.BL.Dtos.Common;

/// <summary>חוזה הדפדוף המשותף לכל הרשימות ב-API: עמוד אחד של פריטים, ומספר הפריטים הכולל.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)
{
    /// <summary>יש עוד פריטים אחרי העמוד הזה. משמש את כפתור "טען עוד".</summary>
    public bool HasMore => (long)Page * PageSize < Total;
}
