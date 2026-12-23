using AngleSharp.Css.Dom;
using Ganss.Xss;
using Store.DAL.Entities;

namespace Store.BL.Domain;

/// <summary>
/// כללי התוכן שהמנהלת מזינה (F28): קישורים בטוחים, וסינון ה-HTML של עמודי התוכן (D35), כדי שקוד זדוני לא יגיע לאתר.
/// </summary>
public static class ContentRules
{
    // תגיות שהעורך הפשוט מייצר. כל השאר (script, style, iframe, img, טפסים) נמחק.
    private static readonly string[] AllowedTags =
        ["h2", "h3", "h4", "p", "br", "strong", "b", "em", "i", "u", "ul", "ol", "li", "a", "blockquote"];

    private static readonly HtmlSanitizer Sanitizer = CreateSanitizer();

    /// <summary>
    /// קישור בטוח: https מלא, או נתיב פנימי באתר שמתחיל ב-"/" (לא "//", שהדפדפן מפרש כאתר אחר). בלי רווחים.
    /// </summary>
    public static bool IsSafeUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url.Any(char.IsWhiteSpace) || url.Contains('\\'))
        {
            return false;
        }

        if (url.StartsWith('/'))
        {
            return !url.StartsWith("//", StringComparison.Ordinal);
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Length > 0;
    }

    /// <summary>האם עמוד התוכן מוצג באתר: עמוד מהרשימה הקבועה שיש בו תוכן (הקישורים באתר ומפת האתר, D73).</summary>
    public static bool IsPublishedPage(string slug, bool isEmpty) => !isEmpty && ContentPageSlugs.IsKnown(slug);

    /// <summary>
    /// משאיר רק את התגיות המותרות ואת href בקישורים (https, mailto, tel או נתיב פנימי). מחזיר מחרוזת ריקה כשלא נשאר
    /// תוכן אמיתי, כדי שעמוד שמכיל רק תגיות ריקות ייחשב ריק.
    /// </summary>
    public static string SanitizeHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return "";
        }

        var clean = Sanitizer.Sanitize(html).Trim();
        var text = System.Text.RegularExpressions.Regex.Replace(clean, "<[^>]*>|&nbsp;", "");
        return string.IsNullOrWhiteSpace(text) ? "" : clean;
    }

    /// <summary>מסנן עם רשימה סגורה של תגיות ותכונות, בלי CSS ובלי תמונות. הגדרה אחת, משותפת לכל הבקשות.</summary>
    private static HtmlSanitizer CreateSanitizer()
    {
        var options = new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(AllowedTags, StringComparer.OrdinalIgnoreCase),
            AllowedAttributes = new HashSet<string>(["href"], StringComparer.OrdinalIgnoreCase),
            AllowedSchemes = new HashSet<string>(["https", "mailto", "tel"], StringComparer.OrdinalIgnoreCase),
            UriAttributes = new HashSet<string>(["href"], StringComparer.OrdinalIgnoreCase),
            AllowedCssProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            AllowedAtRules = new HashSet<CssRuleType>(),
        };

        var sanitizer = new HtmlSanitizer(options);
        // קישור יחסי ("/about") נשמר כמו שהוא; קישור לפרוטוקול אחר (javascript:, http:) נמחק. "//", לוכסן הפוך ורווחים
        // נמחקים גם הם, כי הדפדפן מפרש לוכסן הפוך כלוכסן ("/\evil.example.com" = אתר אחר), כמו ב-IsSafeUrl.
        sanitizer.FilterUrl += (_, e) =>
        {
            var url = e.OriginalUrl;
            if (url.StartsWith("//", StringComparison.Ordinal) || url.Contains('\\') || url.Any(char.IsWhiteSpace))
            {
                e.SanitizedUrl = null;
            }
        };
        return sanitizer;
    }
}
