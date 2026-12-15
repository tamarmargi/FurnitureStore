using Store.DAL.External.Turnstile;

namespace Store.Tests.Integration;

/// <summary>
/// Turnstile מדומה לבדיקות: הטוקן קובע את התוצאה. "pass" = עבר, "down" = Cloudflare לא זמין, כל טוקן אחר (או חסר) =
/// נכשל, כמו בוט.
/// </summary>
public sealed class FakeTurnstileVerifier : ITurnstileVerifier
{
    public const string PassToken = "pass";
    public const string UnavailableToken = "down";

    /// <summary>התוצאה לפי הטוקן.</summary>
    public Task<TurnstileOutcome> VerifyAsync(string? token, string? remoteIp, CancellationToken ct) =>
        Task.FromResult(token switch
        {
            PassToken => TurnstileOutcome.Passed,
            UnavailableToken => TurnstileOutcome.Unavailable,
            _ => TurnstileOutcome.Failed,
        });
}
