using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Store.BL.Services.Email;

/// <summary>שמות התבניות שנשמרים בעמודה Template בתור המיילים.</summary>
public static class EmailTemplateNames
{
    public const string PasswordReset = "PasswordReset";
    public const string TwoFactorCode = "TwoFactorCode";
    public const string AdminInvite = "AdminInvite";
    public const string EmailChange = "EmailChange";
    public const string EmailChanged = "EmailChanged";
    public const string OrderConfirmation = "OrderConfirmation";
    public const string StoreNewOrder = "StoreNewOrder";
    public const string StoreNewLead = "StoreNewLead";
}

/// <summary>
/// The store as the emails show it: the name, and for customer emails the phone, the store email, address and opening
/// hours (from the store details, read when the email is sent, so they are current; empty when not filled yet) and the
/// site's address.
/// </summary>
public sealed record EmailStore(string Name, string Phone = "", string Address = "", string OpeningHours = "", string SiteUrl = "",
    string Email = "");

/// <summary>
/// בונה את המיילים מתבנית ונתונים: עברית, מימין לשמאל, ומתחילים ב-בס"ד (docs/email-templates.md).
/// כל ערך מהנתונים מקודד ל-HTML, כדי ששם שהמשתמש הקליד לא יוכל להזריק קוד למייל.
/// </summary>
public static class EmailTemplates
{
    /// <summary>The emails that go to customers: they end with the store's details (D69). The rest go to the store or its admins.</summary>
    public static readonly IReadOnlySet<string> CustomerTemplates = new HashSet<string>
    {
        EmailTemplateNames.OrderConfirmation,
        EmailTemplateNames.PasswordReset,
        EmailTemplateNames.EmailChange,
        EmailTemplateNames.EmailChanged,
    };

    /// <summary>
    /// A store email safe inside a mailto link: one @, no spaces, control or direction marks, none of the characters that
    /// start link parts, and no "," or ";" (a second recipient).
    /// </summary>
    private static readonly Regex SafeMailAddress =
        new(@"^[^\s\p{C}@<>""'?&#%:/\\,;]+@[^\s\p{C}@<>""'?&#%:/\\,;]+$", RegexOptions.CultureInvariant);

    /// <summary>האם המייל בטוח לקישור mailto בתחתית המיילים (גם בדיקת השמירה של פרטי החנות משתמשת בזה).</summary>
    public static bool IsSafeMailAddress(string email) => SafeMailAddress.IsMatch(email.Trim());

    /// <summary>
    /// מחזיר נושא וגוף HTML לתבנית; במיילים ללקוחות מוסיף בסוף את פרטי החנות. זורק InvalidOperationException אם התבנית
    /// לא מוכרת.
    /// </summary>
    public static (string Subject, string HtmlBody) Render(string template, string payloadJson, EmailStore shop)
    {
        var storeName = shop.Name;
        var footer = CustomerTemplates.Contains(template) ? StoreFooter(shop) : "";
        var data = JsonSerializer.Deserialize<Dictionary<string, string>>(payloadJson) ?? [];
        string Value(string key) => WebUtility.HtmlEncode(data.GetValueOrDefault(key, ""));

        // רשימה משורות שמופרדות בירידת שורה, כל שורה מקודדת בנפרד.
        string Lines(string key) => "<ul>" + string.Concat(data.GetValueOrDefault(key, "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => $"<li>{WebUtility.HtmlEncode(line)}</li>")) + "</ul>";

        // שורה שמופיעה רק כשיש ערך.
        string Optional(string key, string prefix, string suffix = "", bool inline = false)
        {
            var value = data.GetValueOrDefault(key);
            if (string.IsNullOrWhiteSpace(value))
            {
                return "";
            }

            var text = $"{WebUtility.HtmlEncode(prefix)}{WebUtility.HtmlEncode(value)}{WebUtility.HtmlEncode(suffix)}";
            return inline ? text : $"<p>{text}</p>";
        }
        var store = WebUtility.HtmlEncode(storeName);

        return template switch
        {
            EmailTemplateNames.PasswordReset => (
                $"איפוס סיסמה – {storeName}",
                Layout(store, footer, $"""
                    <p>שלום {Value("name")},</p>
                    <p>קיבלנו בקשה לאיפוס הסיסמה שלך. כדי לבחור סיסמה חדשה, לחצו על הקישור:</p>
                    <p><a href="{Value("url")}">לבחירת סיסמה חדשה</a></p>
                    <p>הקישור תקף לזמן מוגבל. אם לא ביקשת איפוס סיסמה, אפשר להתעלם מהמייל הזה.</p>
                    """)),
            EmailTemplateNames.EmailChange => (
                $"אישור כתובת מייל חדשה – {storeName}",
                Layout(store, footer, $"""
                    <p>שלום,</p>
                    <p>ביקשת להחליף את כתובת המייל בחשבון שלך ב{store} לכתובת הזו. כדי לאשר, לחצו על הקישור:</p>
                    <p><a href="{Value("url")}">לאישור הכתובת החדשה</a></p>
                    <p>הקישור תקף לזמן מוגבל. אם לא ביקשת את השינוי, אפשר להתעלם מהמייל, והכתובת לא תשתנה.</p>
                    """)),
            EmailTemplateNames.EmailChanged => (
                $"כתובת המייל בחשבון הוחלפה – {storeName}",
                Layout(store, footer, $"""
                    <p>שלום,</p>
                    <p>כתובת המייל בחשבון שלך ב{store} הוחלפה לכתובת אחרת, ומעכשיו נכנסים לחשבון עם הכתובת החדשה.</p>
                    <p>אם לא ביקשת את השינוי, פנו אלינו בטלפון החנות בהקדם, כדי שנחזיר את החשבון אליך.</p>
                    """)),
            EmailTemplateNames.AdminInvite => (
                $"הוספת לממשק הניהול – {storeName}",
                Layout(store, footer, $"""
                    <p>שלום {Value("name")},</p>
                    <p>הוספת כמנהל בממשק הניהול של {store}. כדי להיכנס, יש לבחור סיסמה בקישור:</p>
                    <p><a href="{Value("url")}">לבחירת סיסמה</a></p>
                    <p>בכל כניסה לממשק הניהול יישלח אליך קוד אימות במייל. הקישור תקף לזמן מוגבל; אחריו אפשר להשתמש ב"שכחתי סיסמה".</p>
                    """)),
            EmailTemplateNames.TwoFactorCode => (
                $"קוד כניסה לממשק הניהול – {storeName}",
                Layout(store, footer, $"""
                    <p>שלום {Value("name")},</p>
                    <p>קוד הכניסה שלך לממשק הניהול:</p>
                    <p style="font-size:28px;font-weight:bold;letter-spacing:6px">{Value("code")}</p>
                    <p>הקוד תקף לכמה דקות. אם לא ניסית להתחבר, מומלץ להחליף סיסמה.</p>
                    """)),
            EmailTemplateNames.OrderConfirmation => (
                $"הזמנה מספר {data.GetValueOrDefault("orderNumber")} התקבלה בהצלחה – {storeName}",
                Layout(store, footer, $"""
                    <p>שלום {Value("firstName")},</p>
                    <p>תודה שבחרת ב{store}! ההזמנה שלך התקבלה והתשלום אושר.</p>
                    <p>מספר הזמנה: {Value("orderNumber")}<br>תאריך: {Value("orderDate")}</p>
                    <h3>מה הזמנת</h3>
                    {Lines("items")}
                    <h3>סיכום תשלום</h3>
                    <p>סכום המוצרים: {Value("subtotal")} ₪<br>{Optional("discount", "", inline: true)}{(string.IsNullOrEmpty(data.GetValueOrDefault("discount")) ? "" : "<br>")}הובלה: {Value("deliveryFee")} ₪<br>
                    סה"כ שולם: {Value("total")} ₪ ({Value("installments")} תשלומים)</p>
                    <h3>כתובת להובלה</h3>
                    <p>{Value("address")}</p>
                    {Optional("notes", "הערות למוביל: ")}
                    <h3>מה קורה עכשיו?</h3>
                    <ol>
                    <li>אנחנו מכינים את ההזמנה.{Optional("leadTime", " זמן אספקה משוער: ", " ימי עבודה.", inline: true)}</li>
                    <li>כשההזמנה תהיה מוכנה, נציג שלנו יתקשר אליך לתאם יום ושעה להובלה.</li>
                    <li>ההובלה וההרכבה מתבצעות אצלך בבית.</li>
                    </ol>
                    <p>חשבונית המס תישלח אלייך במייל נפרד מנדרים פלוס, מערכת התשלומים שלנו.</p>
                    """)),
            EmailTemplateNames.StoreNewOrder => (
                $"הזמנה חדשה {data.GetValueOrDefault("orderNumber")} – {data.GetValueOrDefault("total")} ₪",
                Layout(store, footer, $"""
                    <p>הזמנה חדשה התקבלה ושולמה.</p>
                    <p>מספר הזמנה: {Value("orderNumber")} · {Value("orderDateTime")}</p>
                    <h3>לקוח</h3>
                    <p>{Value("fullName")} · {Value("phone")} · {Value("email")}<br>{Value("address")}<br>
                    הערות למוביל: {Value("notes")}</p>
                    <h3>מוצרים</h3>
                    {Lines("items")}
                    <h3>תשלום</h3>
                    <p>סה"כ {Value("total")} ₪ · {Value("installments")} תשלומים · אישור נדרים פלוס {Value("approvalNumber")}</p>
                    <p>צעד הבא: להעביר לייצור או לליקוט, ולתאם הובלה עם הלקוח בטלפון.</p>
                    <p><a href="{Value("adminUrl")}">לפתיחת ההזמנה בממשק הניהול</a></p>
                    """)),
            EmailTemplateNames.StoreNewLead => (
                $"{(data.GetValueOrDefault("spam") == "true" ? "[חשוד כספאם] " : "")}{data.GetValueOrDefault("typeLabel")} – {storeName}",
                Layout(store, footer, $"""
                    {(data.GetValueOrDefault("spam") == "true" ? "<p><b>הפנייה נכשלה בבדיקת הספאם. כדאי לבדוק לפני שחוזרים אליה.</b></p>" : "")}
                    <p>{Value("typeLabel")} התקבלה באתר{Optional("receivedAt", " ב-", inline: true)}.</p>
                    <h3>לאן לחזור</h3>
                    <p>{Value("name")}{Optional("phone", " · ", inline: true)}{Optional("email", " · ", inline: true)}</p>
                    {Optional("productName", "מוצר: ")}
                    {Optional("options", "בחירות: ")}
                    {Optional("city", "עיר: ")}
                    {Optional("dimensions", "מידות רצויות: ")}
                    {(string.IsNullOrWhiteSpace(data.GetValueOrDefault("message")) ? "" : $"<p style=\"white-space:pre-line\">{Value("message")}</p>")}
                    {(string.IsNullOrEmpty(data.GetValueOrDefault("productUrl")) ? "" : $"<p><a href=\"{Value("productUrl")}\">לעמוד המוצר</a></p>")}
                    <p><a href="{Value("adminUrl")}">לפנייה בממשק הניהול</a></p>
                    """)),
            _ => throw new InvalidOperationException($"Unknown email template '{template}'."),
        };
    }

    /// <summary>המעטפת המשותפת לכל המיילים: כיוון RTL, בס"ד בראש, חתימה בשם החנות, ואחריה פרטי החנות (במיילים ללקוחות).</summary>
    private static string Layout(string encodedStoreName, string footer, string body) => $"""
        <!DOCTYPE html>
        <html lang="he" dir="rtl">
        <head><meta charset="utf-8"></head>
        <body style="direction:rtl;text-align:right;font-family:Arial,sans-serif">
        <p>בס"ד</p>
        {body}
        <p>תודה,<br>צוות {encodedStoreName}</p>
        {footer}
        </body>
        </html>
        """;

    /// <summary>
    /// פרטי החנות בתחתית מייל ללקוח (D69, D71): טלפון לחיוג (גם מספר כוכבית), מייל החנות לכתיבה, כתובת אולם התצוגה, שעות
    /// הפתיחה (שורה לכל שורה) וקישור לאתר (רק http/https תקין). פרט שלא מולא (או מייל בתווים לא בטוחים לקישור) לא מוצג;
    /// בלי אף פרט — רק הקישור, ובלי כתובת אתר — כלום. לא זורק.
    /// </summary>
    public static string StoreFooter(EmailStore shop)
    {
        var phone = shop.Phone.Trim();
        var email = shop.Email.Trim();
        if (!IsSafeMailAddress(email)) email = "";
        var address = shop.Address.Trim();
        var hours = shop.OpeningHours.Trim();
        var site = shop.SiteUrl.Trim().TrimEnd('/');
        var lines = new List<string>();
        var ways = new List<string>();
        if (phone.Length > 0)
        {
            ways.Add($"התקשרו אלינו ל-<a href=\"tel:{WebUtility.HtmlEncode(new string(phone.Where(c => char.IsAsciiDigit(c) || c is '+' or '*').ToArray()))}\" dir=\"ltr\">{WebUtility.HtmlEncode(phone)}</a>");
        }

        if (email.Length > 0)
        {
            var encoded = WebUtility.HtmlEncode(email);
            ways.Add($"כתבו לנו ל-<a href=\"mailto:{encoded}\" dir=\"ltr\">{encoded}</a>");
        }

        if (address.Length > 0)
        {
            ways.Add($"בואו לאולם התצוגה ב{WebUtility.HtmlEncode(address)}");
        }

        if (ways.Count > 0)
        {
            // "א, ב, או ג": כל דרך אחרי פסיק, והאחרונה עם "או".
            var sentence = ways.Count == 1 ? ways[0] : string.Join(", ", ways[..^1]) + ", או " + ways[^1];
            lines.Add($"יש שאלה? {sentence}.");
        }

        if (hours.Length > 0)
        {
            lines.Add("שעות פתיחה:<br>" + string.Join("<br>", hours.Split('\n').Select(l => WebUtility.HtmlEncode(l.Trim())).Where(l => l.Length > 0)));
        }

        if (Uri.TryCreate(site, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
        {
            lines.Add($"<a href=\"{WebUtility.HtmlEncode(site)}\" dir=\"ltr\">{WebUtility.HtmlEncode(uri.Host)}</a>");
        }

        return lines.Count == 0
            ? ""
            : $"<hr style=\"border:0;border-top:1px solid #ddd\"><p style=\"color:#555;font-size:14px\">{string.Join("<br>", lines)}</p>";
    }
}
