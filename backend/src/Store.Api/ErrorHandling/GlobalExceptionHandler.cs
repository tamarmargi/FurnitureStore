using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.Api.ErrorHandling;

/// <summary>
/// ממיר כל חריגה שלא טופלה לתשובת ProblemDetails אחידה: קלט לא תקין = 400 עם השגיאות לפי שדה,
/// וכל השאר = 500 בלי פרטים פנימיים, עם traceId לאיתור בלוג.
/// בקשה שהדפדפן ביטל לא מגיעה לכאן: ה-ExceptionHandlerMiddleware מחזיר לה 499 בעצמו.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>מטפל בחריגה ומחזיר true כשנכתבה תשובה, כך שה-Pipeline לא ממשיך לטפל בה.</summary>
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails problem;
        if (exception is ValidationException validation)
        {
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            problem = new ValidationProblemDetails(validation.Errors.ToDictionary(e => e.Key, e => e.Value))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "הקלט אינו תקין.",
            };
        }
        else
        {
            // SanitizingSink מחליף את החריגה בגרסה נקייה ממידע אישי לפני הכתיבה.
            // תבנית הנתיב ולא הנתיב עצמו: בנתיב יכול להיות טוקן סודי של הזמנה (D43).
            logger.LogError(exception, "Unhandled exception for {Method} {Route}",
                httpContext.Request.Method, Startup.LoggingStartup.RouteOf(httpContext));
            httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
            problem = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "אירעה שגיאה בשרת. נסו שוב בעוד רגע.",
            };
        }

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }
}
