using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using MimeKit.Text;

namespace Store.DAL.External.Email;

/// <summary>
/// Settings for real sending over SMTP (section Email:Smtp). Off while Host is empty; the same code works with Gmail for
/// a test and with Amazon SES in the cloud (T-71), only the settings change. The password is never kept in appsettings:
/// user-secrets on the development PC, an environment variable or a secrets store on the server.
/// </summary>
public sealed record SmtpOptions
{
    public const string SectionName = "Email:Smtp";

    public string Host { get; init; } = "";
    public int Port { get; init; } = 587;
    public string UserName { get; init; } = "";
    public string Password { get; init; } = "";

    /// <summary>The address the emails come from, e.g. noreply@the-store's-domain.</summary>
    public string FromAddress { get; init; } = "";

    /// <summary>The sender name shown in the inbox; empty = the store's name.</summary>
    public string FromName { get; init; } = "";

    /// <summary>Gives up on a server that does not answer, so the outbox tries again later.</summary>
    public int TimeoutSeconds { get; init; } = 30;

    /// <summary>האם השליחה האמיתית מופעלת (יש שרת בהגדרות).</summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(Host);

    /// <summary>ההגדרות כטקסט (ללוג או לדיבוג) — בלי הסיסמה.</summary>
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Host = {Host}, Port = {Port}, UserName = {UserName}, Password = ***, FromAddress = {FromAddress}, ")
            .Append($"FromName = {FromName}, TimeoutSeconds = {TimeoutSeconds}");
        return true;
    }
}

/// <summary>
/// שולח מיילים באמת, דרך שרת SMTP (MailKit): חיבור מוצפן (STARTTLS בפורט 587, או SSL בפורט 465), התחברות כשיש שם משתמש,
/// ושליחה. נכשל = זורק, וה-Outbox מנסה שוב. לא כותב ללוג כתובות או תוכן.
/// </summary>
public sealed class SmtpEmailSender(SmtpOptions options, string defaultFromName) : IEmailSender
{
    /// <summary>
    /// מתחבר לשרת, שולח את המייל ומתנתק; זורק כשהשרת דחה או לא ענה. תשובת שרת שדחה נזרקת רק עם הקודים, בלי הטקסט שלה
    /// (שיכול לכלול את כתובת הנמען), כי היא נשמרת ב-LastError.
    /// </summary>
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var mime = BuildMessage(message, options, defaultFromName);
        using var client = new SmtpClient { Timeout = options.TimeoutSeconds * 1000 };
        try
        {
            var security = options.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await client.ConnectAsync(options.Host, options.Port, security, ct);
            if (!string.IsNullOrEmpty(options.UserName))
            {
                await client.AuthenticateAsync(options.UserName, options.Password, ct);
            }

            await client.SendAsync(new SendRequest(mime), ct);
        }
        catch (SmtpCommandException ex)
        {
            throw new InvalidOperationException($"SMTP server refused the email ({ex.ErrorCode}, {(int)ex.StatusCode}).");
        }

        // The server already took the email: a failed goodbye must not make the outbox send it again.
        try
        {
            await client.DisconnectAsync(true, CancellationToken.None);
        }
        catch (Exception)
        {
            // Sent; the connection closes with the client.
        }
    }

    /// <summary>בונה את המייל: השולח מההגדרות (או שם החנות), הנמען, נושא ותוכן HTML ב-UTF-8.</summary>
    public static MimeMessage BuildMessage(EmailMessage message, SmtpOptions options, string defaultFromName)
    {
        var fromName = string.IsNullOrWhiteSpace(options.FromName) ? defaultFromName : options.FromName;
        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(fromName, options.FromAddress));
        mime.To.Add(MailboxAddress.Parse(message.To));
        mime.Subject = message.Subject;
        mime.Body = new TextPart(TextFormat.Html) { Text = message.HtmlBody };
        return mime;
    }
}
