using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Store.Api.Startup;
using Store.BL.Results;
using Store.BL.Services.Payments;

namespace Store.Api.Controllers;

/// <summary>
/// ה-callback שרת-לשרת מנדרים פלוס (R5, D82). פתוח בלי התחברות, ולכן לא סומכים עליו לפני שבודקים את המקור: חתימת
/// HMAC על הגוף הגולמי (ורשימת כתובות ה-IP כשכבה משלימה). אחר כך השירות בודק את ההזמנה, הטוקן והסכום.
/// </summary>
[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(
    IPaymentCallbackService callbacks,
    IOptions<NedarimPaymentOptions> options,
    IHostApplicationLifetime lifetime,
    ILogger<PaymentsController> logger) : ControllerBase
{
    private const int MaxBodyBytes = 16 * 1024;

    /// <summary>
    /// מקבל את ה-JSON של חלון התשלום; created = מזהה העסקה שהאתר פתח ([ID] בכתובת). נדרים פלוס שולחת פעם אחת ולא
    /// מנסה שוב, ולכן כל מקרה שטופל עונה 200 (גם כפילות, ניסיון שנכשל, חריגה שנשמרה לטיפול, ועדכון כללי של המוסד),
    /// עם WEBDocID = מספר ההזמנה כשהיא ידועה (נשמר בהיסטוריה של נדרים פלוס להצלבה). 401 כשהמקור לא אומת; 400 כשהגוף
    /// לא תקין או שחסר מזהה עסקה; 503 כשהנתונים השתנו במקביל שוב ושוב (ההתאמה מול ההיסטוריה תקלוט את העסקה).
    /// אחרי האימות התשלום נרשם גם אם נדרים פלוס ניתקה את החיבור באמצע.
    /// </summary>
    [HttpPost("nedarim/callback")]
    [EnableRateLimiting(RateLimitingStartup.PaymentCallbackPolicy)]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> NedarimCallback([FromQuery] string? created, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        var body = buffer.ToArray();
        var remoteIp = HttpContext.Connection.RemoteIpAddress;

        var check = NedarimCallbackVerifier.Check(options.Value, body, Request.Headers["X-Nedarim-Timestamp"],
            Request.Headers["X-Nedarim-Signature"], remoteIp, DateTimeOffset.UtcNow);
        if (check is not (CallbackCheck.Signed or CallbackCheck.TrustedSource))
        {
            logger.LogWarning("Payment callback rejected: {Reason}, from {RemoteIp}", check, remoteIp);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "מקור העדכון לא אומת.");
        }

        if (remoteIp is not null && !NedarimCallbackVerifier.IsAllowedIp(options.Value, remoteIp))
        {
            // החתימה תקינה, אבל הכתובת לא ברשימה: ייתכן שנדרים פלוס החליפה כתובות (webhook-ips.txt).
            logger.LogWarning("Signed payment callback came from {RemoteIp}, which is not in Nedarim:AllowedIps", remoteIp);
        }

        var notification = NedarimCallbackParser.Parse(body, created);
        if (notification is null)
        {
            logger.LogInformation("Payment callback without a payment-window result was ignored");
            return Ok();
        }

        if (!notification.Approved)
        {
            logger.LogInformation("Payment attempt for transaction {CreatedId} failed: {Code}", notification.CreatedId,
                NedarimCallbackParser.FailureCode(body) ?? "declined");
            return Ok();
        }

        // Nedarim does not resend a callback, so once the request is verified the payment is recorded even if Nedarim
        // closes the connection meanwhile (the retries can take a second); only a server shutdown or 30 s stop it.
        using var processing = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
        processing.CancelAfter(TimeSpan.FromSeconds(30));
        return await callbacks.HandleAsync(notification, processing.Token) switch
        {
            PaymentCallbackResult.Busy => Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "העסקה לא עובדה כרגע."),
            PaymentCallbackResult.Paid paid => Answer(paid.OrderNumber),
            PaymentCallbackResult.AlreadyProcessed done => Answer(done.OrderNumber),
            PaymentCallbackResult.Recorded recorded => Answer(recorded.OrderNumber),
            PaymentCallbackResult.AttemptFailed => Ok(),
            _ => throw new InvalidOperationException("Unhandled payment callback result."),
        };
    }

    /// <summary>200, עם WEBDocID = מספר ההזמנה כשהיא ידועה (מילון, כדי שהשם יישאר בדיוק כפי שנדרים פלוס מצפה).</summary>
    private IActionResult Answer(int? orderNumber) =>
        orderNumber is { } number ? Ok(new Dictionary<string, int> { ["WEBDocID"] = number }) : Ok();
}
