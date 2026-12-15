namespace Store.DAL.External.Turnstile;

/// <summary>תוצאת בדיקת Turnstile (F39).</summary>
public enum TurnstileOutcome
{
    /// <summary>Cloudflare אישר שזה אדם.</summary>
    Passed,

    /// <summary>הטוקן חסר, פג או לא תקין: כנראה בוט.</summary>
    Failed,

    /// <summary>Cloudflare לא ענה (תקלה, זמן ארוך). לא מסמנים ספאם, כדי לא לאבד פנייה אמיתית.</summary>
    Unavailable,

    /// <summary>אין מפתח סודי בהגדרות (פיתוח, או לפני שנפתח חשבון Cloudflare).</summary>
    NotConfigured,
}

/// <summary>בדיקת הטוקן של Cloudflare Turnstile בשרת (F39, R11).</summary>
public interface ITurnstileVerifier
{
    /// <summary>שולח את הטוקן מהטופס ואת ה-IP של הלקוח ל-Cloudflare ומחזיר את התוצאה. לא זורק בתקלת רשת.</summary>
    Task<TurnstileOutcome> VerifyAsync(string? token, string? remoteIp, CancellationToken ct);
}
