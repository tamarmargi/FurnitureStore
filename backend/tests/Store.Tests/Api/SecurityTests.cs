using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Store.Api.Startup;

namespace Store.Tests.Api;

/// <summary>הקשחת ה-API (T-54, D43): כותרות אבטחה, לוג בקשה בלי הנתיב עצמו, מפתח המגבלות ב-IPv6, ושאין סודות בהגדרות.</summary>
[Collection(LoggingCollection.Name)]
public sealed partial class SecurityTests(StoreApiFactory factory) : IClassFixture<StoreApiFactory>
{
    private readonly CollectingSink _logs = new();

    /// <summary>ה-API עם Controller של בדיקות ו-Sink שאוסף את הלוג.</summary>
    private HttpClient CreateClient() =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(ThrowingController).Assembly);
                services.AddSingleton<ILogEventSink>(_logs);
            }))
            .CreateClient();

    /// <summary>כל תשובה, גם שגיאה, יוצאת עם כותרות האבטחה ובלי כותרת Server.</summary>
    [Fact]
    public async Task Responses_CarrySecurityHeaders()
    {
        using var client = CreateClient();

        foreach (var url in new[] { "/api/health", "/test-errors/validation", "/no-such-page" })
        {
            var response = await client.GetAsync(url);
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
            Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
            Assert.StartsWith("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
            Assert.False(response.Headers.Contains("Server"));
        }
    }

    /// <summary>שורת הלוג של בקשה כוללת את תבנית הנתיב ולא את הנתיב עצמו או את ה-Query, גם לא כמאפיין נסתר.</summary>
    [Fact]
    public async Task RequestLog_HasRouteTemplateOnly()
    {
        using var client = CreateClient();

        await client.GetAsync("/test-errors/validation?phone=0501234567");

        var request = _logs.Events.Single(e => e.MessageTemplate.Text.StartsWith("HTTP ", StringComparison.Ordinal));
        Assert.Equal("\"test-errors/validation\"", request.Properties["RequestRoute"].ToString());
        Assert.False(request.Properties.ContainsKey("RequestPath"));
        Assert.DoesNotContain("0501234567", request.RenderMessage());
    }

    /// <summary>שגיאת שרת בנתיב עם טוקן: הלוג כולל את תבנית הנתיב ולא את הטוקן, בשום אירוע ובשום מאפיין.</summary>
    [Fact]
    public async Task ServerError_LogHasNoToken()
    {
        using var client = CreateClient();
        var token = Guid.NewGuid().ToString();

        var response = await client.GetAsync($"/test-errors/orders/{token}/status");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(_logs.Events, e => e.Level == LogEventLevel.Error);
        Assert.All(_logs.Events, e =>
        {
            Assert.DoesNotContain(token, e.RenderMessage());
            Assert.All(e.Properties.Values, v => Assert.DoesNotContain(token, v.ToString()));
        });
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    /// <summary>רשתות ה-Proxy: רשימה או ערך מופרד בפסיקים; ערך לא תקין עוצר את העלייה עם הודעה ברורה.</summary>
    [Fact]
    public void KnownNetworks_ParsedOrRejected()
    {
        static Microsoft.Extensions.Configuration.IConfiguration Config(params (string Key, string Value)[] values) =>
            new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

        Assert.Equal(2, SecurityStartup.KnownNetworks(Config(("ReverseProxy:KnownNetworks:0", "10.0.0.0/16"),
            ("ReverseProxy:KnownNetworks:1", "2001:db8::/32"))).Count);
        Assert.Equal(2, SecurityStartup.KnownNetworks(Config(("ReverseProxy:KnownNetworks", "10.0.0.0/16, 172.16.0.0/12"))).Count);
        Assert.Empty(SecurityStartup.KnownNetworks(Config()));
        Assert.Contains("10.0.0.5", Assert.Throws<InvalidOperationException>(() =>
            SecurityStartup.KnownNetworks(Config(("ReverseProxy:KnownNetworks", "10.0.0.5")))).Message);
    }

    /// <summary>IPv4 כמו שהיא; IPv6 לפי הרשת (64 ביטים), כך שכתובות שונות באותה רשת חולקות מגבלה; IPv4 בתוך IPv6 = IPv4.</summary>
    [Theory]
    [InlineData("203.0.113.7", "203.0.113.7")]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2::/64")]
    [InlineData("::ffff:198.51.100.4", "198.51.100.4")]
    public void ClientKey_GroupsIpv6ByNetwork(string address, string expected)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);

        Assert.Equal(expected, RateLimitingStartup.ClientKey(context));
    }

    /// <summary>
    /// קובצי ההגדרות שב-Git בלי סודות: מחרוזת חיבור בלי סיסמה, ומפתחות (Turnstile, AWS, נדרים פלוס) ריקים. הסודות מגיעים
    /// ממשתני סביבה או מ-User Secrets (D43).
    /// </summary>
    [Fact]
    public void Settings_ContainNoSecrets()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Store.Api");
        var files = Directory.GetFiles(folder, "appsettings*.json");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotMatch(PasswordPattern(), text);
            Assert.DoesNotMatch(FilledSecretPattern(), text);
        }
    }

    /// <summary>סיסמה בתוך מחרוזת חיבור (Password= או Pwd=).</summary>
    [GeneratedRegex("(Password|Pwd)\\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex PasswordPattern();

    /// <summary>שדה שהשם שלו מסתיים ב-Secret, SecretKey, ApiKey, AccessKey או Token, עם ערך לא ריק.</summary>
    [GeneratedRegex("\"\\w*(Secret|SecretKey|ApiKey|AccessKey|Token)\"\\s*:\\s*\"[^\"]+\"", RegexOptions.IgnoreCase)]
    private static partial Regex FilledSecretPattern();

    /// <summary>Sink שאוסף את אירועי הלוג לבדיקה.</summary>
    private sealed class CollectingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public IReadOnlyCollection<LogEvent> Events => _events;

        /// <summary>שומר את האירוע.</summary>
        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
    }
}
