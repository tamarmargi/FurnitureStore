using System.Net;
using System.Text.Json;

namespace Store.BL.Services.Email;

/// <summary>שמות התבניות שנשמרים בעמודה Template בתור המיילים.</summary>
public static class EmailTemplateNames
{
    public const string PasswordReset = "PasswordReset";
    public const string TwoFactorCode = "TwoFactorCode";
}

/// <summary>
/// בונה את המיילים מתבנית ונתונים: עברית, מימין לשמאל, ומתחילים ב-בס"ד (docs/email-templates.md).
/// כל ערך מהנתונים מקודד ל-HTML, כדי ששם שהמשתמש הקליד לא יוכל להזריק קוד למייל.
/// </summary>
public static class EmailTemplates
{
    /// <summary>מחזיר נושא וגוף HTML לתבנית. זורק InvalidOperationException אם התבנית לא מוכרת.</summary>
    public static (string Subject, string HtmlBody) Render(string template, string payloadJson, string storeName)
    {
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(payloadJson) ?? [];
        string Value(string key) => WebUtility.HtmlEncode(data.GetValueOrDefault(key, ""));
        var store = WebUtility.HtmlEncode(storeName);

        return template switch
        {
            EmailTemplateNames.PasswordReset => (
                $"איפוס סיסמה – {storeName}",
                Layout(store, $"""
                    <p>שלום {Value("name")},</p>
                    <p>קיבלנו בקשה לאיפוס הסיסמה שלך. כדי לבחור סיסמה חדשה, לחצו על הקישור:</p>
                    <p><a href="{Value("url")}">לבחירת סיסמה חדשה</a></p>
                    <p>הקישור תקף לזמן מוגבל. אם לא ביקשת איפוס סיסמה, אפשר להתעלם מהמייל הזה.</p>
                    """)),
            EmailTemplateNames.TwoFactorCode => (
                $"קוד כניסה לממשק הניהול – {storeName}",
                Layout(store, $"""
                    <p>שלום {Value("name")},</p>
                    <p>קוד הכניסה שלך לממשק הניהול:</p>
                    <p style="font-size:28px;font-weight:bold;letter-spacing:6px">{Value("code")}</p>
                    <p>הקוד תקף לכמה דקות. אם לא ניסית להתחבר, מומלץ להחליף סיסמה.</p>
                    """)),
            _ => throw new InvalidOperationException($"Unknown email template '{template}'."),
        };
    }

    /// <summary>המעטפת המשותפת לכל המיילים: כיוון RTL, בס"ד בראש, וחתימה בשם החנות.</summary>
    private static string Layout(string encodedStoreName, string body) => $"""
        <!DOCTYPE html>
        <html lang="he" dir="rtl">
        <head><meta charset="utf-8"></head>
        <body style="direction:rtl;text-align:right;font-family:Arial,sans-serif">
        <p>בס"ד</p>
        {body}
        <p>תודה,<br>צוות {encodedStoreName}</p>
        </body>
        </html>
        """;
}
