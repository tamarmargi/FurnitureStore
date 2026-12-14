using System.Globalization;
using System.Text;

namespace Store.DAL.Search;

/// <summary>
/// נרמול טקסט לחיפוש (R2): אותו נרמול רץ על טקסט המוצר שנשמר במסד ועל מה שהלקוח מקליד, כך שהבדלי כתיב בסיסיים
/// לא מפריעים: אותיות קטנות, בלי ניקוד, וו→ו ויי→י (כתיב מלא וחסר), וסימנים (מקף, גרש, נקודה) הופכים לרווח.
/// נמצא ב-DAL כי גם הישות Product משתמשת בו כדי לעדכן את SearchText.
/// </summary>
public static class SearchTextNormalizer
{
    public const int MaxQueryWords = 6;

    /// <summary>טקסט מנורמל: מילים מאותיות וספרות בלבד, מופרדות ברווח אחד.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var builder = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant())
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue; // ניקוד וטעמים
            }

            builder.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        var normalized = builder.ToString()
            .Replace("וו", "ו", StringComparison.Ordinal)
            .Replace("יי", "י", StringComparison.Ordinal);

        return string.Join(' ', normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>המילים לחיפוש מתוך מה שהלקוח הקליד, אחרי נרמול, בלי כפילויות, עד 6 מילים.</summary>
    public static IReadOnlyList<string> Words(string? query) =>
        Normalize(query)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Distinct()
            .Take(MaxQueryWords)
            .ToList();
}
