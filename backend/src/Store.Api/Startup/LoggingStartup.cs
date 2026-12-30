using Serilog;
using Serilog.Core;
using Serilog.Events;
using Store.Api.ErrorHandling;

namespace Store.Api.Startup;

public static class LoggingStartup
{
    private const string ConsoleTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {TraceId}{NewLine}{SafeException}";

    /// <summary>
    /// מחליף את הלוגים של ASP.NET ב-Serilog. רמות הלוג נקראות מ-appsettings, אבל ה-Sinks מוגדרים כאן בקוד,
    /// כדי שכל אחד מהם יהיה עטוף ב-SanitizingSink ולא יקבל מידע אישי (R11). לכל שרת Logger משלו (preserveStaticLogger):
    /// בלי זה כל שרת שעולה מחליף את Log.Logger הגלובלי, ושרתי בדיקה במקביל כותבים זה ללוג של זה.
    /// </summary>
    public static WebApplicationBuilder AddStoreLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, config) => config
            .ReadFrom.Configuration(builder.Configuration)
            // ה-Middleware של ASP.NET כותב חריגה במלואה (כולל מידע אישי שבהודעה). GlobalExceptionHandler כותב אותה בעצמו, מסוננת.
            .MinimumLevel.Override("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogEventLevel.Fatal)
            .Enrich.FromLogContext()
            .WriteTo.Sink(new SanitizingSink(CreateSinks(services))),
            preserveStaticLogger: true);

        return builder;
    }

    /// <summary>
    /// שורת לוג אחת לכל בקשה. נכתבת תבנית הנתיב (api/orders/{token}/status), לא הנתיב עצמו ולא ה-Query String: בנתיב
    /// יכול להיות טוקן סודי (עמוד ההזמנה, D15) או Slug, וב-Query חיפוש לפי טלפון או שם (T-54). בקשה בלי Endpoint (404,
    /// קובץ תמונה) נרשמת בלי נתיב. נרשם לפני UseExceptionHandler, כך שהוא רואה את קוד התשובה הסופי ולא את החריגה.
    /// </summary>
    public static WebApplication UseStoreRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            // ה-Logger של השרת הזה (לא Log.Logger הגלובלי, preserveStaticLogger ב-AddStoreLogging).
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>();
            options.MessageTemplate = "HTTP {RequestMethod} {RequestRoute} responded {StatusCode} in {Elapsed:0} ms";
            // בלי RequestPath (הנתיב המלא) גם כמאפיין נסתר של האירוע: רק השיטה, התבנית, הקוד והזמן.
            options.GetMessageTemplateProperties = (context, _, elapsed, statusCode) =>
            [
                new LogEventProperty("RequestMethod", new ScalarValue(context.Request.Method)),
                new LogEventProperty("RequestRoute", new ScalarValue(RouteOf(context))),
                new LogEventProperty("StatusCode", new ScalarValue(statusCode)),
                new LogEventProperty("Elapsed", new ScalarValue(elapsed)),
            ];
            options.GetLevel = (context, _, exception) =>
                context.RequestAborted.IsCancellationRequested ? LogEventLevel.Information
                : exception is not null || context.Response.StatusCode >= 500 ? LogEventLevel.Error
                : LogEventLevel.Information;
        });

        // התבנית נשמרת כבר עכשיו (הניתוב כבר בחר Endpoint), כי טיפול השגיאות מנקה את ה-Endpoint לפני שהלוג נכתב.
        app.Use((context, next) =>
        {
            context.Items[RouteItem] = (context.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint)?.RoutePattern.RawText;
            return next(context);
        });

        return app;
    }

    private const string RouteItem = "store.requestRoute";

    /// <summary>תבנית הנתיב של הבקשה (api/orders/{token}/status), או "(no endpoint)". לשימוש בכל לוג שמזכיר בקשה.</summary>
    public static string RouteOf(HttpContext context) =>
        context.Items[RouteItem] as string
        ?? (context.GetEndpoint() as Microsoft.AspNetCore.Routing.RouteEndpoint)?.RoutePattern.RawText
        ?? "(no endpoint)";

    /// <summary>ה-Sinks שאליהם נכתב הלוג: Console, וכל ILogEventSink שנרשם ב-DI (למשל בבדיקות או בפריסה).</summary>
    private static ILogEventSink CreateSinks(IServiceProvider services)
    {
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .WriteTo.Console(outputTemplate: ConsoleTemplate);

        foreach (var sink in services.GetServices<ILogEventSink>())
        {
            configuration.WriteTo.Sink(sink);
        }

        return configuration.CreateLogger();
    }
}
