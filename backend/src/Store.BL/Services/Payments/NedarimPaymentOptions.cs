using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Store.BL.Services.Payments;

/// <summary>
/// הגדרות התשלום בנדרים פלוס מהסעיף "Nedarim" (D82). פרטי המוסד עצמם (MosadId, ApiValid, ApiPassword) נקראים בשכבת
/// הנתונים; כאן מה שהאתר צריך: חלון התשלום, כתובת ה-callback, ואימות ה-callback (חתימה וכתובות IP).
/// </summary>
public sealed class NedarimPaymentOptions
{
    public const string SectionName = "Nedarim";

    /// <summary>חלון התשלום של שיטה 3. תמיד עם www, אחרת חלון Google Pay נסגר מיד.</summary>
    public string IframeUrl { get; set; } = "https://www.matara.pro/nedarimplus/iframe/v3/";

    /// <summary>הכתובת הציבורית של ה-API לבניית כתובת ה-callback. ריק = Store:PublicBaseUrl (אותו דומיין).</summary>
    public string? CallbackBaseUrl { get; set; }

    /// <summary>מייל למפתח כששליחת ה-callback נכשלה. במוסד הבדיקות (0) חובה.</summary>
    public string? CallbackMailError { get; set; }

    /// <summary>
    /// מפתחות חתימת ה-HMAC (whsec_...). כמה מפתחות = החלפת מפתח בלי חלון שבו callback נדחה. מגיע מסודות, לא מ-appsettings.
    /// </summary>
    public List<string> WebhookSecrets { get; set; } = [];

    /// <summary>
    /// האם callback חייב חתימה. כבוי רק במוסד הבדיקות (0), שאין בו חתימה; אז מתקבל רק callback מכתובות ה-IP של נדרים פלוס.
    /// </summary>
    public bool RequireSignature { get; set; } = true;

    /// <summary>כתובות ה-IP שמהן נדרים פלוס שולחת callback (https://www.matara.pro/nedarimplus/webhook-ips.txt).</summary>
    public List<string> AllowedIps { get; set; } = ["18.196.146.117", "18.194.219.73"];

    /// <summary>כמה רחוקה מותר שתהיה חותמת הזמן של callback (הגנה מפני שליחה חוזרת).</summary>
    public TimeSpan SignatureTolerance { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>כל כמה זמן ההתאמה מול היסטוריית העסקאות רצה (מכסה של 20 פניות בשעה).</summary>
    public TimeSpan ReconcileInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>הטקסט על כפתור התשלום בחלון, במקום "תרומה".</summary>
    public string ButtonText { get; set; } = "תשלום";
}

/// <summary>תוצאת בדיקת המקור של callback.</summary>
public enum CallbackCheck
{
    /// <summary>חתימה תקינה.</summary>
    Signed,

    /// <summary>בלי חתימה, ממוסד הבדיקות ומכתובת IP של נדרים פלוס (RequireSignature כבוי).</summary>
    TrustedSource,

    /// <summary>חסרה חתימה, או שלא הוגדר מפתח כשחתימה חובה.</summary>
    MissingSignature,

    /// <summary>החתימה לא תואמת לאף מפתח.</summary>
    BadSignature,

    /// <summary>חותמת הזמן רחוקה מדי מהשעה הנוכחית.</summary>
    StaleTimestamp,

    /// <summary>בלי חתימה ומכתובת שאינה של נדרים פלוס.</summary>
    UntrustedSource,
}

/// <summary>
/// בודק ש-callback באמת הגיע מנדרים פלוס: HMAC-SHA256 בהקסה קטנה על timestamp + "." + הגוף הגולמי, בכותרות
/// X-Nedarim-Timestamp ו-X-Nedarim-Signature (v1=...), בהשוואה בזמן קבוע. רשימת ה-IP היא שכבה משלימה בלבד.
/// </summary>
public static class NedarimCallbackVerifier
{
    /// <summary>
    /// כשיש מפתחות: חובה חתימה תקינה בחלון הזמן. בלי מפתחות: נדחה כשחתימה חובה, ואחרת מתקבל רק מכתובת IP מוכרת.
    /// </summary>
    public static CallbackCheck Check(NedarimPaymentOptions options, ReadOnlySpan<byte> body, string? timestamp,
        string? signature, IPAddress? remoteIp, DateTimeOffset now)
    {
        var secrets = options.WebhookSecrets.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (secrets.Count == 0)
        {
            return options.RequireSignature ? CallbackCheck.MissingSignature
                : IsAllowedIp(options, remoteIp) ? CallbackCheck.TrustedSource
                : CallbackCheck.UntrustedSource;
        }

        var hex = signature?.Trim();
        if (hex is not null && hex.StartsWith("v1=", StringComparison.Ordinal))
        {
            hex = hex[3..];
        }

        if (string.IsNullOrEmpty(hex) || !long.TryParse(timestamp?.Trim(), out var seconds))
        {
            return CallbackCheck.MissingSignature;
        }

        var signed = Encoding.UTF8.GetBytes(timestamp!.Trim() + ".");
        var message = new byte[signed.Length + body.Length];
        signed.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(signed.Length));
        var received = Encoding.ASCII.GetBytes(hex.ToLowerInvariant());
        var valid = secrets.Any(secret =>
        {
            var expected = Encoding.ASCII.GetBytes(Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret.Trim()), message)));
            return CryptographicOperations.FixedTimeEquals(expected, received);
        });
        if (!valid)
        {
            return CallbackCheck.BadSignature;
        }

        return Math.Abs(now.ToUnixTimeSeconds() - seconds) > options.SignatureTolerance.TotalSeconds
            ? CallbackCheck.StaleTimestamp
            : CallbackCheck.Signed;
    }

    /// <summary>האם הכתובת ברשימת הכתובות של נדרים פלוס (גם בצורת IPv4 שממופה ל-IPv6).</summary>
    public static bool IsAllowedIp(NedarimPaymentOptions options, IPAddress? remoteIp)
    {
        if (remoteIp is null)
        {
            return false;
        }

        var address = remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp;
        return options.AllowedIps.Any(ip => IPAddress.TryParse(ip.Trim(), out var allowed) && allowed.Equals(address));
    }
}
