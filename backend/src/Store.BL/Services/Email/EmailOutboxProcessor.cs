using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Services.Content;
using Store.DAL.Entities;
using Store.DAL.External.Email;
using Store.DAL.Repositories;

namespace Store.BL.Services.Email;

/// <summary>שולח את המיילים שממתינים בתור. נקרא שוב ושוב ממשימת רקע.</summary>
public interface IEmailOutboxProcessor
{
    /// <summary>שולח את המיילים שהגיע זמנם ומחזיר כמה נשלחו בהצלחה.</summary>
    Task<int> ProcessDueAsync(CancellationToken ct);
}

/// <summary>
/// מעבד את תור המיילים: בונה כל מייל מהתבנית, שולח, ומעדכן סטטוס.
/// בכישלון מנסה שוב עם המתנה שגדלה (2, 4, 8, 16 דקות), ואחרי 5 ניסיונות מסמן Failed.
/// מייל שלא נשלח בזמן (קוד אימות אחרי 10 דקות, קישור איפוס אחרי שעתיים) מסומן Expired ולא נשלח.
/// בכל סיום (נשלח, נכשל, פג תוקף) הנתונים נמחקים מהטבלה, כי הם כוללים סודות.
/// כשאין שולח מוגדר (Production עד שייבחר ספק), רק מטפל בתפוגה, ושאר המיילים מחכים בתור.
/// פרטי החנות למיילים ללקוחות נקראים בזמן השליחה (מה-Cache של פרטי האתר), כך שהם תמיד עדכניים (D69).
/// </summary>
public sealed class EmailOutboxProcessor(
    IEmailOutboxRepository repository,
    IContentQueryService content,
    IOptions<StoreOptions> storeOptions,
    ILogger<EmailOutboxProcessor> logger,
    IEmailSender? sender = null) : IEmailOutboxProcessor
{
    public const int BatchSize = 20;
    public const int MaxAttempts = 5;
    private const string ClearedPayload = "{}";

    /// <summary>כמה זמן מייל מכל תבנית עדיין שימושי ללקוח. תואם לתוקף של הקוד או הטוקן שבתוכו.</summary>
    private static readonly Dictionary<string, TimeSpan> Lifetimes = new()
    {
        [EmailTemplateNames.TwoFactorCode] = TimeSpan.FromMinutes(10),
        [EmailTemplateNames.PasswordReset] = TimeSpan.FromHours(2),
    };

    private static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// מטפל בכל מייל בנפרד, כך שמייל אחד שנכשל לא עוצר את האחרים. השינויים נשמרים בסוף — וגם כשהשרת נעצר באמצע הסבב,
    /// כדי שמיילים שכבר יצאו יסומנו Sent ולא יישלחו שוב ללקוח.
    /// </summary>
    public async Task<int> ProcessDueAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var due = await repository.GetDueAsync(BatchSize, now, ct);
        var sent = 0;
        var changed = false;
        EmailStore? shop = null;

        try
        {
            foreach (var message in due)
            {
                if (message.CreatedAt + Lifetimes.GetValueOrDefault(message.Template, DefaultLifetime) < now)
                {
                    message.Status = EmailStatus.Expired;
                    message.PayloadJson = ClearedPayload;
                    message.LastError = "Expired before it could be sent.";
                    logger.LogWarning("Email {MessageId} ({Template}) expired before sending", message.Id, message.Template);
                    changed = true;
                    continue;
                }

                if (sender is null)
                {
                    continue;
                }

                changed = true;
                try
                {
                    // Only customer emails show the store details: the others (a sign-in code) never wait for them.
                    var store = EmailTemplates.CustomerTemplates.Contains(message.Template)
                        ? shop ??= await StoreForEmailsAsync(ct)
                        : new EmailStore(storeOptions.Value.Name);
                    var (subject, body) = EmailTemplates.Render(message.Template, message.PayloadJson, store);
                    await sender.SendAsync(new EmailMessage(message.To, subject, body), ct);

                    message.Status = EmailStatus.Sent;
                    message.SentAt = DateTime.UtcNow;
                    message.PayloadJson = ClearedPayload;
                    sent++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    MarkFailedAttempt(message, ex);
                }
            }
        }
        catch (OperationCanceledException) when (changed)
        {
            // Stopping mid-batch: what already went out is saved as Sent before giving up.
            await repository.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        if (changed)
        {
            await repository.SaveChangesAsync(ct);
        }

        return sent;
    }

    /// <summary>
    /// שם החנות, ופרטי החנות (כולל מייל החנות, D71) לתחתית המיילים ללקוחות. כשאי אפשר לקרוא אותם, המייל נשלח בלי הפרטים (רק שם החנות וקישור
    /// לאתר) — עדיף מעיכוב של קוד כניסה או אישור הזמנה.
    /// </summary>
    private async Task<EmailStore> StoreForEmailsAsync(CancellationToken ct)
    {
        var options = storeOptions.Value;
        try
        {
            var site = await content.GetSiteInfoAsync(ct);
            return new EmailStore(options.Name, site.Phone, site.Address, site.OpeningHours, options.PublicBaseUrl, site.Email);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Store details could not be read for emails; sending without them");
            return new EmailStore(options.Name, SiteUrl: options.PublicBaseUrl);
        }
    }

    /// <summary>מעדכן ניסיון שנכשל: עוד ניסיון מאוחר יותר, או Failed אחרי המקסימום. ללוג נכתבים רק המזהה ומספר הניסיון.</summary>
    private void MarkFailedAttempt(EmailOutboxMessage message, Exception ex)
    {
        message.Attempts++;
        message.LastError = Truncate($"{ex.GetType().Name}: {ex.Message}", 2000);

        if (message.Attempts >= MaxAttempts)
        {
            message.Status = EmailStatus.Failed;
            message.PayloadJson = ClearedPayload;
            logger.LogError("Email {MessageId} ({Template}) failed permanently after {Attempts} attempts",
                message.Id, message.Template, message.Attempts);
        }
        else
        {
            message.NextAttemptAt = DateTime.UtcNow.AddMinutes(Math.Pow(2, message.Attempts));
            logger.LogWarning("Email {MessageId} ({Template}) failed, attempt {Attempts}",
                message.Id, message.Template, message.Attempts);
        }
    }

    /// <summary>מקצר טקסט לאורך העמודה במסד.</summary>
    private static string Truncate(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..maxLength];
}
