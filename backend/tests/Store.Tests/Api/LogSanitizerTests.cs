using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using Store.Api.ErrorHandling;

namespace Store.Tests.Api;

public sealed class LogSanitizerTests
{
    /// <summary>מיילים, טלפונים בכל פורמט נפוץ וערכים כפולים מהודעות המסד מוחלפים ב-[redacted].</summary>
    [Theory]
    [InlineData("duplicate (customer@example.com)", "duplicate ([redacted])")]
    [InlineData("phone 0501234567 failed", "phone [redacted] failed")]
    [InlineData("phone 050-123-4567", "phone [redacted]")]
    [InlineData("phone +972 50 123 4567", "phone [redacted]")]
    [InlineData("a@b.co and 03-1234567", "[redacted] and [redacted]")]
    [InlineData("The duplicate key value is (רחוב הגפן 12, בית שמש).", "The duplicate key value is ([redacted]).")]
    public void Sanitize_RemovesPersonalData(string input, string expected)
    {
        Assert.Equal(expected, LogSanitizer.Sanitize(input));
    }

    /// <summary>מספרים קצרים (מזהה הזמנה, מספר שורה) נשארים, כדי שהלוג יישאר שימושי.</summary>
    [Theory]
    [InlineData("Order 10421 not found")]
    [InlineData("Timeout after 30000 ms at line 42")]
    public void Sanitize_KeepsShortNumbers(string input)
    {
        Assert.Equal(input, LogSanitizer.Sanitize(input));
    }

    /// <summary>null וטקסט ריק מחזירים מחרוזת ריקה.</summary>
    [Fact]
    public void Sanitize_Null_ReturnsEmpty()
    {
        Assert.Equal("", LogSanitizer.Sanitize(null));
    }

    /// <summary>ה-Sink מוריד את החריגה הגולמית, מוסיף SafeException נקי, ומנקה ערכי טקסט שנרשמו בטעות.</summary>
    [Fact]
    public void SanitizingSink_StripsExceptionAndCleansProperties()
    {
        LogEvent? written = null;
        var sink = new SanitizingSink(new DelegateSink(e => written = e));
        var template = new MessageTemplateParser().Parse("Order for {Email}");
        var original = new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Error,
            new InvalidOperationException("failed for x@y.com"), template,
            [new LogEventProperty("Email", new ScalarValue("x@y.com"))]);

        sink.Emit(original);

        Assert.NotNull(written);
        Assert.Null(written.Exception);
        Assert.Equal("Order for \"[redacted]\"", written.RenderMessage());
        var safe = written.Properties[SanitizingSink.SafeExceptionProperty].ToString();
        Assert.Contains("System.InvalidOperationException", safe);
        Assert.DoesNotContain("x@y.com", safe);
    }

    /// <summary>Sink שמעביר כל אירוע לפונקציה, לבדיקה.</summary>
    private sealed class DelegateSink(Action<LogEvent> onEmit) : ILogEventSink
    {
        /// <summary>קורא לפונקציה עם האירוע.</summary>
        public void Emit(LogEvent logEvent) => onEmit(logEvent);
    }
}
