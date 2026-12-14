namespace Store.DAL.External.Email;

/// <summary>מייל מוכן לשליחה: נמען, נושא ותוכן HTML.</summary>
public sealed record EmailMessage(string To, string Subject, string HtmlBody);

/// <summary>
/// שליחת מייל בפועל. המימוש מוחלף לפי הסביבה: בפיתוח כתיבה לקבצים, ובהמשך ספק אמיתי (D19: הממשק והמימוש ב-DAL).
/// </summary>
public interface IEmailSender
{
    /// <summary>שולח את המייל. זורק חריגה אם השליחה נכשלה, כדי שה-Outbox ינסה שוב.</summary>
    Task SendAsync(EmailMessage message, CancellationToken ct);
}
