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
    /// כדי שכל אחד מהם יהיה עטוף ב-SanitizingSink ולא יקבל מידע אישי (R11).
    /// </summary>
    public static WebApplicationBuilder AddStoreLogging(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, config) => config
            .ReadFrom.Configuration(builder.Configuration)
            // ה-Middleware של .NET 9 כותב כל חריגה במלואה לפני ה-Handler שלנו. GlobalExceptionHandler כותב אותה בעצמו.
            .MinimumLevel.Override("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogEventLevel.Fatal)
            .Enrich.FromLogContext()
            .WriteTo.Sink(new SanitizingSink(CreateSinks(services))));

        return builder;
    }

    /// <summary>
    /// שורת לוג אחת לכל בקשה. נכתב רק הנתיב, בלי Query String, כי שם יכולים להיות חיפוש לפי טלפון או שם.
    /// נרשם לפני UseExceptionHandler, כך שהוא רואה את קוד התשובה הסופי ולא את החריגה.
    /// </summary>
    public static WebApplication UseStoreRequestLogging(this WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0} ms";
            options.GetLevel = (context, _, exception) =>
                context.RequestAborted.IsCancellationRequested ? LogEventLevel.Information
                : exception is not null || context.Response.StatusCode >= 500 ? LogEventLevel.Error
                : LogEventLevel.Information;
        });

        return app;
    }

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
