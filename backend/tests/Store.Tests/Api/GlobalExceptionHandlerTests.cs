using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Store.Api.ErrorHandling;

namespace Store.Tests.Api;

/// <summary>בדיקות של טיפול השגיאות דרך כל ה-Pipeline: קודי תשובה, ProblemDetails, ושאין מידע אישי בלוג.</summary>
[Collection(LoggingCollection.Name)]
public sealed class GlobalExceptionHandlerTests(StoreApiFactory factory)
    : IClassFixture<StoreApiFactory>
{
    private readonly CollectingSink _logs = new();

    /// <summary>מפעיל את ה-API עם Controller של בדיקות שזורק חריגות, ועם Sink שאוסף את כל אירועי הלוג.</summary>
    private HttpClient CreateClient() =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(ThrowingController).Assembly);
                services.AddSingleton<ILogEventSink>(_logs);
            }))
            .CreateClient();

    /// <summary>ValidationException הופך ל-400 עם ProblemDetails ורשימת השגיאות לפי שדה, ולא נרשם כשגיאה.</summary>
    [Fact]
    public async Task ValidationException_Returns400WithFieldErrors()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/test-errors/validation");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("גודל העמוד גדול מדי.", json.RootElement.GetProperty("errors").GetProperty("PageSize")[0].GetString());
        Assert.True(json.RootElement.TryGetProperty("traceId", out _));
        Assert.DoesNotContain(_logs.Events, e => e.Level >= LogEventLevel.Error);
    }

    /// <summary>חריגה לא צפויה הופכת ל-500 כללי, בלי ההודעה הפנימית (שיכולה לכלול מידע אישי).</summary>
    [Fact]
    public async Task UnexpectedException_Returns500WithoutInternalDetails()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/test-errors/crash");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(ThrowingController.Email, body);
        Assert.DoesNotContain("InvalidOperationException", body);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(500, json.RootElement.GetProperty("status").GetInt32());
        Assert.True(json.RootElement.TryGetProperty("traceId", out _));
    }

    /// <summary>
    /// בכל הלוגים של בקשה שנכשלה, מכל מקור (ASP.NET, Handler, לוג הבקשה), אין מייל וטלפון, ואין אובייקט חריגה גולמי.
    /// החריגה עצמה כן מתועדת, אחרי ניקוי, כדי שאפשר יהיה לאתר את הבאג.
    /// </summary>
    [Fact]
    public async Task UnexpectedException_NoPersonalDataInAnyLog()
    {
        using var client = CreateClient();

        await client.GetAsync("/test-errors/crash");

        var rendered = _logs.Events.Select(Render).ToList();
        Assert.NotEmpty(rendered);
        Assert.All(rendered, text =>
        {
            Assert.DoesNotContain(ThrowingController.Email, text);
            Assert.DoesNotContain(ThrowingController.Phone, text);
        });
        Assert.All(_logs.Events, e => Assert.Null(e.Exception));
        Assert.Contains(rendered, text => text.Contains("System.InvalidOperationException"));
    }

    /// <summary>ה-traceId בתשובה הוא אותו TraceId שנרשם בלוג, כדי שאפשר יהיה למצוא את השגיאה לפי צילום מסך.</summary>
    [Fact]
    public async Task UnexpectedException_TraceIdMatchesLog()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/test-errors/crash");

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var traceId = json.RootElement.GetProperty("traceId").GetString();
        Assert.Contains(_logs.Events, e => e.Level == LogEventLevel.Error && e.TraceId?.ToString() == traceId);
    }

    /// <summary>נתיב שלא קיים מחזיר 404 בפורמט ProblemDetails, כמו כל שגיאה אחרת.</summary>
    [Fact]
    public async Task UnknownRoute_Returns404ProblemDetails()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>כל הטקסט של אירוע: ההודעה, כל המאפיינים והחריגה אם נשארה.</summary>
    private static string Render(LogEvent e) =>
        e.RenderMessage() + " " + string.Join(" ", e.Properties.Values) + " " + e.Exception;

    /// <summary>Sink שאוסף את כל אירועי הלוג של הבדיקה.</summary>
    private sealed class CollectingSink : ILogEventSink
    {
        private readonly ConcurrentQueue<LogEvent> _events = new();

        public IReadOnlyCollection<LogEvent> Events => _events;

        /// <summary>שומר את האירוע.</summary>
        public void Emit(LogEvent logEvent) => _events.Enqueue(logEvent);
    }
}
