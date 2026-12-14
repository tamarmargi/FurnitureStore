using System.Text;
using System.Text.RegularExpressions;

namespace Store.Api.ErrorHandling;

/// <summary>
/// מסיר מטקסט מיילים, מספרי טלפון וערכים כפולים מהודעות המסד, לפני שהוא נכתב ללוג.
/// הודעות שגיאה של SQL Server על מפתח כפול כוללות את הערך עצמו, ולפי כללי הפרויקט אסור שמידע אישי יגיע ללוגים.
/// </summary>
public static partial class LogSanitizer
{
    public const string Redacted = "[redacted]";

    /// <summary>מחליף את הערך הכפול מהודעת המסד, כל מייל וכל רצף של 9 ספרות ומעלה (טלפון, ת"ז, כרטיס) ב-[redacted].</summary>
    public static string Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var result = DuplicateKeyValuePattern().Replace(text, $"$1({Redacted})");
        result = EmailPattern().Replace(result, Redacted);
        return LongNumberPattern().Replace(result, Redacted);
    }

    /// <summary>תיאור החריגה ללוג: סוג, הודעה אחרי ניקוי ו-Stack Trace, לכל החריגות הפנימיות בשרשרת.</summary>
    public static string DescribeException(Exception exception)
    {
        var details = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            details.Append(current.GetType().FullName)
                .Append(": ")
                .AppendLine(Sanitize(current.Message));
            if (current.StackTrace is not null)
            {
                details.AppendLine(current.StackTrace);
            }
        }

        return details.ToString();
    }

    // "The duplicate key value is (...)" של SQL Server: כל מה שבסוגריים הוא נתון של לקוח, לא רק מייל או טלפון.
    [GeneratedRegex(@"(duplicate key value is\s*)\([^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex DuplicateKeyValuePattern();

    [GeneratedRegex(@"[^\s@'""(),;<>]+@[^\s@'""(),;<>]+\.[A-Za-z]{2,}")]
    private static partial Regex EmailPattern();

    // ספרות עם מפרידים אופציונליים (רווח, מקף, נקודה), לפחות 9 ספרות ברצף: 050-123-4567, +972 50 1234567.
    [GeneratedRegex(@"\+?\d(?:[\s\-.]?\d){8,}")]
    private static partial Regex LongNumberPattern();
}
