using System.Text;

namespace Store.DAL.External.Email;

/// <summary>
/// "שליחה" לפיתוח בלבד: כותב כל מייל כקובץ HTML לתיקייה מקומית, כדי שאפשר יהיה לפתוח קישור איפוס או קוד אימות
/// בלי ספק מיילים. לא נרשם בסביבת Production.
/// </summary>
public sealed class FileEmailSender(string folder) : IEmailSender
{
    /// <summary>כותב את המייל לקובץ חדש עם חותמת זמן בשם.</summary>
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        var fileName = $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.html";
        var content = new StringBuilder()
            .AppendLine("<!-- To: " + System.Net.WebUtility.HtmlEncode(message.To) + " -->")
            .AppendLine("<!-- Subject: " + System.Net.WebUtility.HtmlEncode(message.Subject) + " -->")
            .Append(message.HtmlBody)
            .ToString();

        await File.WriteAllTextAsync(Path.Combine(folder, fileName), content, Encoding.UTF8, ct);
    }
}
