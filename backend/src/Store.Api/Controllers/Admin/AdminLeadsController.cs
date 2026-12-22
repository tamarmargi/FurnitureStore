using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Leads;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Leads;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ניהול הפניות מהאתר (F31, D66): רשימה עם סינון, פנייה מלאה, עדכון סטטוס/ספאם/הערה ומחיקה. כל שמירה עם RowVersion
/// (409 עם המצב העדכני). למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/leads")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminLeadsController(
    IAdminLeadQueryService leadQuery,
    IAdminLeadCommandService leadCommands) : ControllerBase
{
    /// <summary>רשימת פניות מדופדפת, החדשות קודם. 200, או 400 לפרמטרים לא תקינים.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminLeadListItemDto>>> List([FromQuery] AdminLeadQueryParameters query,
        CancellationToken ct) =>
        Ok(await leadQuery.ListAsync(query, ct));

    /// <summary>פנייה מלאה. 200 או 404.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminLeadDto>> Get(int id, CancellationToken ct)
    {
        var lead = await leadQuery.GetAsync(id, ct);
        return lead is null ? LeadNotFound() : Ok(lead);
    }

    /// <summary>עדכון סטטוס, ספאם והערה. 200; 400; 404; 409 עם המצב העדכני.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateLeadRequest request, CancellationToken ct) =>
        ToActionResult(await leadCommands.UpdateAsync(id, request, Actor(), ct));

    /// <summary>מחיקה: <c>?rowVersion=...</c>. 204; 400; 404; 409 עם המצב העדכני.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] string? rowVersion, CancellationToken ct) =>
        await leadCommands.DeleteAsync(id, rowVersion, ct) switch
        {
            AdminLeadResult<AdminLeadDto>.Success => NoContent(),
            var other => ToActionResult(other),
        };

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult(AdminLeadResult<AdminLeadDto> result) => result switch
    {
        AdminLeadResult<AdminLeadDto>.Success s => Ok(s.Value),
        AdminLeadResult<AdminLeadDto>.NotFound => LeadNotFound(),
        AdminLeadResult<AdminLeadDto>.Conflict c => ConflictWithCurrent(c.Current),
        _ => throw new InvalidOperationException("Unhandled lead result."),
    };

    /// <summary>מי שינה (להיסטוריה): שם המשתמש של המנהלת. נשמר במסד בלבד, לא בלוג.</summary>
    private string Actor() =>
        User.Identity?.Name ?? $"admin:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult LeadNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "הפנייה לא נמצאה.");

    /// <summary>409 בפורמט ProblemDetails, עם המצב העדכני של הפנייה בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(AdminLeadDto current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "הפנייה עודכנה בינתיים. אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
