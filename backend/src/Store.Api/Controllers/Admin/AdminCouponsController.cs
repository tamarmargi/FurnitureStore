using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Coupons;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Coupons;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ניהול קופונים (F32, D41): רשימה, יצירה, עדכון ומחיקה. כל שמירה עם RowVersion (409 עם המצב העדכני). למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/coupons")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminCouponsController(
    IAdminCouponQueryService couponQuery,
    IAdminCouponCommandService couponCommands) : ControllerBase
{
    /// <summary>רשימת קופונים מדופדפת, החדשים קודם. 200, או 400 לפרמטרים לא תקינים.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminCouponDto>>> List([FromQuery] AdminCouponQueryParameters query,
        CancellationToken ct) =>
        Ok(await couponQuery.ListAsync(query, ct));

    /// <summary>קופון לעריכה. 200 או 404.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminCouponDto>> Get(int id, CancellationToken ct)
    {
        var coupon = await couponQuery.GetAsync(id, ct);
        return coupon is null ? CouponNotFound() : Ok(coupon);
    }

    /// <summary>יצירת קופון. 201; 400; 422 כשהקוד תפוס או שהקטגוריה לא קיימת.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(SaveCouponRequest request, CancellationToken ct) =>
        await couponCommands.CreateAsync(request, ct) switch
        {
            CouponResult<AdminCouponDto>.Success s => CreatedAtAction(nameof(Get), new { id = s.Value.Id }, s.Value),
            var other => ToActionResult(other),
        };

    /// <summary>עדכון קופון. 200; 400; 404; 409 עם המצב העדכני; 422.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SaveCouponRequest request, CancellationToken ct) =>
        ToActionResult(await couponCommands.UpdateAsync(id, request, ct));

    /// <summary>מחיקה: <c>?rowVersion=...</c>. 204; 400; 404; 409; 422 כשהקופון כבר שימש בהזמנות.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] string? rowVersion, CancellationToken ct) =>
        await couponCommands.DeleteAsync(id, rowVersion, ct) switch
        {
            CouponResult<AdminCouponDto>.Success => NoContent(),
            var other => ToActionResult(other),
        };

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult(CouponResult<AdminCouponDto> result) => result switch
    {
        CouponResult<AdminCouponDto>.Success s => Ok(s.Value),
        CouponResult<AdminCouponDto>.NotFound => CouponNotFound(),
        CouponResult<AdminCouponDto>.Conflict c => ConflictWithCurrent(c.Current),
        CouponResult<AdminCouponDto>.Invalid i => Invalid(i.Field, i.Message),
        _ => throw new InvalidOperationException("Unhandled coupon result."),
    };

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult CouponNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "הקופון לא נמצא.");

    /// <summary>422 בפורמט ProblemDetails, עם השדה שצריך לתקן (errors), כמו בשגיאות קלט.</summary>
    private static ObjectResult Invalid(string field, string message)
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Title = message,
        };
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status422UnprocessableEntity,
            ContentTypes = { "application/problem+json" },
        };
    }

    /// <summary>409 בפורמט ProblemDetails, עם המצב העדכני של הקופון בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(AdminCouponDto current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "הקופון עודכן בינתיים. אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
