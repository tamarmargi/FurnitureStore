using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace Store.DAL.External.Turnstile;

/// <summary>הגדרות Turnstile מ-appsettings (Turnstile:SecretKey). המפתח הסודי לא נשמר בקוד (User Secrets או משתנה סביבה).</summary>
public sealed class TurnstileOptions
{
    public const string SectionName = "Turnstile";

    /// <summary>המפתח הסודי מ-Cloudflare. ריק = הבדיקה לא פעילה (NotConfigured).</summary>
    public string? SecretKey { get; set; }
}

/// <summary>
/// מימוש מול ה-API של Cloudflare (siteverify). HttpClient אחד לכל השרת, עם חיבורים שמתחדשים כל כמה דקות (DNS),
/// ומגבלת זמן קצרה, כדי שתקלה אצל Cloudflare לא תעכב את שליחת הטופס.
/// </summary>
public sealed class CloudflareTurnstileVerifier(HttpClient http, TurnstileOptions options, ILogger<CloudflareTurnstileVerifier> logger)
    : ITurnstileVerifier
{
    public static readonly Uri VerifyUri = new("https://challenges.cloudflare.com/turnstile/v0/siteverify");
    private const int MaxTokenLength = 2048;

    /// <summary>
    /// טוקן חסר או ארוך מדי = Failed בלי לפנות ל-Cloudflare. success=false = Failed, חוץ ממפתח שגוי או תקלה אצל
    /// Cloudflare (Unavailable). תקלת רשת, זמן ארוך או תשובה לא צפויה = Unavailable (נרשם בלוג בלי פרטי הלקוח).
    /// ביטול של הבקשה עצמה (ct) ממשיך החוצה.
    /// </summary>
    public async Task<TurnstileOutcome> VerifyAsync(string? token, string? remoteIp, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.SecretKey))
        {
            return TurnstileOutcome.NotConfigured;
        }

        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
        {
            return TurnstileOutcome.Failed;
        }

        var form = new Dictionary<string, string> { ["secret"] = options.SecretKey, ["response"] = token };
        if (!string.IsNullOrWhiteSpace(remoteIp))
        {
            form["remoteip"] = remoteIp;
        }

        try
        {
            using var response = await http.PostAsync(VerifyUri, new FormUrlEncodedContent(form), ct);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(ct);
            if (result?.Success == true)
            {
                return TurnstileOutcome.Passed;
            }

            // מפתח שגוי או תקלה אצל Cloudflare אינם בוט: לא מסמנים ספאם, ומתריעים בלוג (רק קוד השגיאה).
            var serverError = result?.ErrorCodes?.FirstOrDefault(c => ServerErrorCodes.Contains(c));
            if (serverError is not null)
            {
                logger.LogWarning("Turnstile verification failed on the server side: {ErrorCode}", serverError);
                return TurnstileOutcome.Unavailable;
            }

            return TurnstileOutcome.Failed;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException
                                       && !ct.IsCancellationRequested)
        {
            logger.LogWarning("Turnstile verification unavailable: {Error}", ex.GetType().Name);
            return TurnstileOutcome.Unavailable;
        }
    }

    // קודי שגיאה של Cloudflare שמעידים על בעיה בהגדרות או אצלם, ולא על הלקוח (invalid-input-response,
    // timeout-or-duplicate וכו' = Failed).
    private static readonly HashSet<string> ServerErrorCodes =
        ["missing-input-secret", "invalid-input-secret", "internal-error", "bad-request"];

    /// <summary>החלק שנחוץ מתשובת Cloudflare.</summary>
    private sealed record SiteVerifyResponse(
        [property: JsonPropertyName("success")] bool Success,
        [property: JsonPropertyName("error-codes")] string[]? ErrorCodes);
}
