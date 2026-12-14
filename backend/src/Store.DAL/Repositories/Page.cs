using Microsoft.EntityFrameworkCore;

namespace Store.DAL.Repositories;

/// <summary>עמוד אחד שה-Repository מחזיר: הפריטים והספירה הכוללת. ה-BL ממיר אותו ל-PagedResult.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int Total);

public static class PagingExtensions
{
    /// <summary>
    /// מריץ ספירה ועמוד אחד על אותה שאילתה במסד, אחרי הסינון והמיון. השאילתה חייבת להיות ממוינת, אחרת הדפדוף לא יציב.
    /// </summary>
    public static async Task<Page<T>> ToPageAsync<T>(this IQueryable<T> query, int skip, int take, CancellationToken ct)
    {
        // הגנה אחרונה: Validator היה צריך לחסום ערכים כאלה, ולכן זה באג בקוד ולא קלט של לקוח.
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(take);

        var total = await query.CountAsync(ct);
        var items = total == 0 || skip >= total
            ? []
            : await query.Skip(skip).Take(take).ToListAsync(ct);

        return new Page<T>(items, total);
    }
}
