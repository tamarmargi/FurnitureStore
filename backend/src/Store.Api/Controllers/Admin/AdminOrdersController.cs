using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Orders;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ניהול הזמנות (F29): רשימה עם סינון וחיפוש, פרטים, מעברי סטטוס עם RowVersion (R6), היסטוריה (R7) ו-Bulk (R8).
/// למנהלת בלבד, אחרי כניסה עם קוד אימות. התשובות כוללות פרטים אישיים, ולכן לא נשמרות ב-Cache.
/// </summary>
[ApiController]
[Route("api/admin/orders")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminOrdersController(
    IAdminOrderQueryService orderQuery,
    IAdminOrderCommandService orderCommands) : ControllerBase
{
    /// <summary>רשימת הזמנות, מדופדפת. 200, או 400 לפרמטרים לא תקינים.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminOrderListItemDto>>> List(
        [FromQuery] AdminOrderQueryParameters query, CancellationToken ct) =>
        Ok(await orderQuery.ListAsync(query, ct));

    /// <summary>חלונות השעות שאפשר לבחור בתיאום הובלה.</summary>
    [HttpGet("delivery-windows")]
    public ActionResult<DeliveryWindowsDto> DeliveryWindows() => Ok(orderQuery.GetDeliveryWindows());

    /// <summary>פרטי הזמנה. 200 או 404.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminOrderDetailsDto>> Get(int id, CancellationToken ct)
    {
        var order = await orderQuery.GetAsync(id, ct);
        return order is null ? OrderNotFound() : Ok(order);
    }

    /// <summary>היסטוריית הסטטוסים. 200 או 404.</summary>
    [HttpGet("{id:int}/history")]
    public async Task<ActionResult<IReadOnlyList<OrderHistoryEntryDto>>> History(int id, CancellationToken ct)
    {
        var history = await orderQuery.GetHistoryAsync(id, ct);
        return history is null ? OrderNotFound() : Ok(history);
    }

    /// <summary>
    /// עדכון סטטוס. 200 עם ההזמנה המעודכנת; 400 לבקשה לא תקינה; 404; 409 עם המצב העדכני (שדה current) כשמישהו
    /// עדכן לפני כן, או 409 בלי current כשרק המלאי התעדכן במקביל (אפשר לנסות שוב); 422 כשהמעבר לא מותר.
    /// </summary>
    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, UpdateOrderStatusRequest request, CancellationToken ct) =>
        ToActionResult(await orderCommands.UpdateStatusAsync(id, request, Actor(), ct));

    /// <summary>עדכון הערות פנימיות ומועד הובלה. אותם קודים כמו בעדכון סטטוס.</summary>
    [HttpPatch("{id:int}")]
    public async Task<IActionResult> UpdateDetails(int id, UpdateOrderDetailsRequest request, CancellationToken ct) =>
        ToActionResult(await orderCommands.UpdateDetailsAsync(id, request, Actor(), ct));

    /// <summary>עדכון סטטוס לעד 100 הזמנות. 200 עם תוצאה לכל הזמנה (Partial Success), או 400 לבקשה לא תקינה.</summary>
    [HttpPost("status-bulk")]
    public async Task<ActionResult<BulkUpdateResultDto>> BulkUpdateStatus(BulkUpdateOrderStatusRequest request,
        CancellationToken ct) =>
        Ok(await orderCommands.BulkUpdateStatusAsync(request, Actor(), ct));

    /// <summary>ממפה את תוצאת העדכון לקוד HTTP.</summary>
    private IActionResult ToActionResult(UpdateOrderResult result) => result switch
    {
        UpdateOrderResult.Success s => Ok(s.Order),
        UpdateOrderResult.NotFound => OrderNotFound(),
        UpdateOrderResult.Conflict c => ConflictWithCurrent(c.Current),
        UpdateOrderResult.Busy => Problem(statusCode: StatusCodes.Status409Conflict,
            title: "המלאי של מוצר בהזמנה התעדכן באותו רגע. אפשר לנסות שוב."),
        UpdateOrderResult.InvalidTransition i => Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: i.Message),
        _ => throw new InvalidOperationException("Unhandled update order result."),
    };

    /// <summary>
    /// מי ביצע את השינוי, להיסטוריה (R7, F35): שם המשתמש של המנהלת (המייל שלה). נשמר במסד בלבד, לא בלוג.
    /// </summary>
    private string Actor() =>
        User.Identity?.Name ?? $"admin:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult OrderNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "ההזמנה לא נמצאה.");

    /// <summary>409 בפורמט ProblemDetails, עם ההזמנה העדכנית בשדה current, כדי שהמסך יציג מה השתנה.</summary>
    private ObjectResult ConflictWithCurrent(AdminOrderDetailsDto current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "ההזמנה עודכנה בינתיים. אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
