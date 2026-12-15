using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Store.DAL.External.Turnstile;

namespace Store.Tests.External;

/// <summary>בדיקות האימות מול Cloudflare, עם HTTP מדומה: עבר, נכשל, תקלה, ובלי מפתח.</summary>
public sealed class CloudflareTurnstileVerifierTests
{
    /// <summary>HTTP מדומה שמחזיר תשובה קבועה, וזוכר את הבקשה האחרונה.</summary>
    private sealed class StubHandler(Func<HttpResponseMessage> respond) : HttpMessageHandler
    {
        public string? LastBody { get; private set; }
        public int Calls { get; private set; }

        /// <summary>שומר את גוף הבקשה ומחזיר את התשובה הקבועה.</summary>
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond();
        }
    }

    /// <summary>מאמת עם המפתח והתשובה שהבדיקה בחרה.</summary>
    private static (CloudflareTurnstileVerifier Verifier, StubHandler Handler) Create(string? secret, Func<HttpResponseMessage> respond)
    {
        var handler = new StubHandler(respond);
        var verifier = new CloudflareTurnstileVerifier(new HttpClient(handler), new TurnstileOptions { SecretKey = secret },
            NullLogger<CloudflareTurnstileVerifier>.Instance);
        return (verifier, handler);
    }

    /// <summary>תשובת JSON מ-Cloudflare.</summary>
    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    /// <summary>success=true = עבר, והבקשה כוללת את המפתח, הטוקן וה-IP.</summary>
    [Fact]
    public async Task Success_Passes()
    {
        var (verifier, handler) = Create("secret", () => Json("""{"success":true}"""));

        var outcome = await verifier.VerifyAsync("token-1", "1.2.3.4", CancellationToken.None);

        Assert.Equal(TurnstileOutcome.Passed, outcome);
        Assert.Contains("secret=secret", handler.LastBody);
        Assert.Contains("response=token-1", handler.LastBody);
        Assert.Contains("remoteip=1.2.3.4", handler.LastBody);
    }

    /// <summary>success=false = נכשל; טוקן חסר = נכשל בלי לפנות ל-Cloudflare.</summary>
    [Fact]
    public async Task FalseOrMissingToken_Fails()
    {
        var (verifier, handler) = Create("secret", () => Json("""{"success":false,"error-codes":["invalid-input-response"]}"""));

        var rejected = await verifier.VerifyAsync("bad", null, CancellationToken.None);
        var missing = await verifier.VerifyAsync(null, null, CancellationToken.None);

        Assert.Equal((TurnstileOutcome.Failed, TurnstileOutcome.Failed), (rejected, missing));
        Assert.Equal(1, handler.Calls);
    }

    /// <summary>שגיאת שרת, תקלת רשת או תשובה לא צפויה = לא זמין (לא ספאם).</summary>
    [Fact]
    public async Task ErrorsAreUnavailable()
    {
        var (serverError, _) = Create("secret", () => new HttpResponseMessage(HttpStatusCode.InternalServerError));
        var (network, _) = Create("secret", () => throw new HttpRequestException("down"));
        var (garbage, _) = Create("secret", () => Json("<html>"));

        Assert.Equal(TurnstileOutcome.Unavailable, await serverError.VerifyAsync("t", null, CancellationToken.None));
        Assert.Equal(TurnstileOutcome.Unavailable, await network.VerifyAsync("t", null, CancellationToken.None));
        Assert.Equal(TurnstileOutcome.Unavailable, await garbage.VerifyAsync("t", null, CancellationToken.None));
    }

    /// <summary>מפתח שגוי או תקלה אצל Cloudflare = לא זמין (לא ספאם); טוקן כפול או פג = נכשל.</summary>
    [Theory]
    [InlineData("invalid-input-secret", TurnstileOutcome.Unavailable)]
    [InlineData("internal-error", TurnstileOutcome.Unavailable)]
    [InlineData("timeout-or-duplicate", TurnstileOutcome.Failed)]
    public async Task ErrorCodes_DecideOutcome(string code, TurnstileOutcome expected)
    {
        var (verifier, _) = Create("secret", () => Json($$"""{"success":false,"error-codes":["{{code}}"]}"""));

        Assert.Equal(expected, await verifier.VerifyAsync("t", null, CancellationToken.None));
    }

    /// <summary>זמן ארוך מדי (Timeout של HttpClient) = לא זמין; ביטול של הבקשה עצמה ממשיך החוצה.</summary>
    [Fact]
    public async Task TimeoutIsUnavailable_CancellationPropagates()
    {
        var (timeout, _) = Create("secret", () => throw new TaskCanceledException("timeout"));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var (verifier, _) = Create("secret", () => Json("""{"success":true}"""));

        Assert.Equal(TurnstileOutcome.Unavailable, await timeout.VerifyAsync("t", null, CancellationToken.None));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => verifier.VerifyAsync("t", null, cancelled.Token));
    }

    /// <summary>בלי מפתח סודי הבדיקה לא פעילה, ולא פונים ל-Cloudflare.</summary>
    [Fact]
    public async Task NoSecret_IsNotConfigured()
    {
        var (verifier, handler) = Create(null, () => Json("""{"success":true}"""));

        Assert.Equal(TurnstileOutcome.NotConfigured, await verifier.VerifyAsync("t", null, CancellationToken.None));
        Assert.Equal(0, handler.Calls);
    }
}
