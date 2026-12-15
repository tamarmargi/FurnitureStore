namespace Store.BL.Dtos.Common;

/// <summary>תוצאות פריט אחרי פריט בפעולות Bulk (Partial Success, R8, D5): הזמנות ומוצרים.</summary>
public static class BulkItemResults
{
    public const string Updated = "updated";
    public const string Deleted = "deleted";
    public const string NotFound = "notFound";
    public const string Conflict = "conflict";
    public const string InvalidTransition = "invalidTransition";

    /// <summary>הפעולה לא מתאימה לפריט הזה (למשל מבצע במוצר "מחיר לפי הצעה"). Error = הסבר.</summary>
    public const string Invalid = "invalid";
}

/// <summary>תוצאת Bulk: כמה עודכנו (או נמחקו), כמה לא, ומה קרה לכל פריט.</summary>
public sealed record BulkUpdateResultDto(int Updated, int Failed, IReadOnlyList<BulkItemResultDto> Results);

/// <summary>
/// תוצאה לפריט: Result אחד מ-<see cref="BulkItemResults"/>; RowVersion החדש כשעודכן; CurrentStatus בהתנגשות או
/// בפעולה לא מותרת; Error הסבר קצר.
/// </summary>
public sealed record BulkItemResultDto(
    int Id,
    string Result,
    string? RowVersion = null,
    string? CurrentStatus = null,
    string? Error = null);
