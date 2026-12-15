using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.BL.Dtos.Payments;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Payments;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// התאמת תשלומים (F34): רשימת העסקאות מנדרים פלוס שדורשות טיפול, עם הזמנה או בלי, וסגירת התראה.
/// למנהלת בלבד. התשובות לא נשמרות ב-Cache.
/// </summary>
[ApiController]
[Route("api/admin/payments")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminPaymentsController(
    IAdminPaymentQueryService paymentQuery,
    IAdminPaymentCommandService paymentCommands) : ControllerBase
{
    /// <summary>רשימת עסקאות לטיפול, מדופדפת. 200, או 400 לפרמטרים לא תקינים.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminPaymentDto>>> List(
        [FromQuery] AdminPaymentQueryParameters query, CancellationToken ct) =>
        Ok(await paymentQuery.ListAsync(query, ct));

    /// <summary>עסקה אחת. 200 או 404.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminPaymentDto>> Get(int id, CancellationToken ct)
    {
        var payment = await paymentQuery.GetAsync(id, ct);
        return payment is null ? PaymentNotFound() : Ok(payment);
    }

    /// <summary>
    /// סימון התראה כמטופלת. 200 עם העסקה המעודכנת; 400 לבקשה לא תקינה; 404; 409 עם המצב העדכני (שדה current);
    /// 422 כשהעסקה תקינה או שההתראה כבר נסגרה.
    /// </summary>
    [HttpPatch("{id:int}/resolve")]
    public async Task<IActionResult> Resolve(int id, ResolvePaymentRequest request, CancellationToken ct) =>
        await paymentCommands.ResolveAsync(id, request, Actor(), ct) switch
        {
            ResolvePaymentResult.Success s => Ok(s.Payment),
            ResolvePaymentResult.NotFound => PaymentNotFound(),
            ResolvePaymentResult.Conflict c => ConflictWithCurrent(c.Current),
            ResolvePaymentResult.NothingToResolve n => Problem(statusCode: StatusCodes.Status422UnprocessableEntity,
                title: n.Message),
            _ => throw new InvalidOperationException("Unhandled resolve payment result."),
        };

    /// <summary>מי סגר את ההתראה (F35): שם המשתמש של המנהלת. נשמר במסד בלבד, לא בלוג.</summary>
    private string Actor() =>
        User.Identity?.Name ?? $"admin:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult PaymentNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "העסקה לא נמצאה.");

    /// <summary>409 בפורמט ProblemDetails, עם העסקה העדכנית בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(AdminPaymentDto current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "העסקה עודכנה בינתיים. אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
