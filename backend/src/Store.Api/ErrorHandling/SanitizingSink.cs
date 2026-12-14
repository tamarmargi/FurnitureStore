using Serilog.Core;
using Serilog.Events;

namespace Store.Api.ErrorHandling;

/// <summary>
/// עוטף כל Sink של Serilog ומנקה כל אירוע לפני הכתיבה: החריגה המקורית לא נשלחת הלאה (רק SafeException אחרי ניקוי),
/// וכל ערך טקסט עובר דרך LogSanitizer. כך גם לוגים של ASP.NET, EF Core או קוד עתידי לא יכתבו מידע אישי.
/// </summary>
public sealed class SanitizingSink(ILogEventSink inner) : ILogEventSink, IDisposable
{
    public const string SafeExceptionProperty = "SafeException";

    /// <summary>סוגר את ה-Sink הפנימי בסיום האפליקציה, כדי שהודעות אחרונות ייכתבו.</summary>
    public void Dispose() => (inner as IDisposable)?.Dispose();

    /// <summary>בונה אירוע חדש בלי החריגה המקורית ועם ערכי טקסט נקיים, ומעביר אותו ל-Sink הפנימי.</summary>
    public void Emit(LogEvent logEvent)
    {
        var properties = logEvent.Properties
            .Select(p => new LogEventProperty(p.Key, SanitizeValue(p.Value)))
            .ToList();

        if (logEvent.Exception is not null)
        {
            properties.Add(new LogEventProperty(SafeExceptionProperty,
                new ScalarValue(LogSanitizer.DescribeException(logEvent.Exception))));
        }

        inner.Emit(new LogEvent(
            logEvent.Timestamp,
            logEvent.Level,
            exception: null,
            logEvent.MessageTemplate,
            properties,
            logEvent.TraceId ?? default,
            logEvent.SpanId ?? default));
    }

    /// <summary>מנקה ערכי טקסט, גם בתוך רשימות ואובייקטים. ערכים שאינם טקסט (מספרים, תאריכים) נשארים.</summary>
    private static LogEventPropertyValue SanitizeValue(LogEventPropertyValue value) => value switch
    {
        ScalarValue { Value: string text } => new ScalarValue(LogSanitizer.Sanitize(text)),
        SequenceValue sequence => new SequenceValue(sequence.Elements.Select(SanitizeValue)),
        StructureValue structure => new StructureValue(
            structure.Properties.Select(p => new LogEventProperty(p.Name, SanitizeValue(p.Value))),
            structure.TypeTag),
        DictionaryValue dictionary => new DictionaryValue(
            dictionary.Elements.Select(e => new KeyValuePair<ScalarValue, LogEventPropertyValue>(e.Key, SanitizeValue(e.Value)))),
        _ => value,
    };
}
