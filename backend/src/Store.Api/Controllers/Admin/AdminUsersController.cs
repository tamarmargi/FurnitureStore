using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Account;
using Store.BL.Results;
using Store.BL.Services.Account;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// משתמשי הניהול (F35, D42): רשימה, הוספה (מייל לקביעת סיסמה), הסרת הרשאה, וביטול נעילה עם ניתוק. למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/users")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminUsersController(IAdminUserService users) : ControllerBase
{
    /// <summary>כל המנהלים. 200.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> List(CancellationToken ct) =>
        Ok(await users.ListAsync(CurrentUserId(), ct));

    /// <summary>הוספת מנהל. 201; 400; 422 כשהמייל כבר של מנהל.</summary>
    [HttpPost]
    public async Task<IActionResult> Add(AddAdminUserRequest request, CancellationToken ct) =>
        await users.AddAsync(request, CurrentUserId(), ct) switch
        {
            AdminUserResult.Success s => StatusCode(StatusCodes.Status201Created, s.User),
            var other => ToActionResult(other),
        };

    /// <summary>הסרת הרשאת הניהול (החשבון נשאר כלקוח). 204; 404; 422 בהסרה עצמית או של המנהל האחרון.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken ct) =>
        await users.RemoveAsync(id, CurrentUserId(), ct) switch
        {
            AdminUserResult.Success => NoContent(),
            var other => ToActionResult(other),
        };

    /// <summary>ביטול נעילה וניתוק מכל המכשירים. 200 עם המנהל; 404.</summary>
    [HttpPost("{id:int}/unlock")]
    public async Task<IActionResult> Unlock(int id, CancellationToken ct) =>
        ToActionResult(await users.UnlockAndSignOutAsync(id, CurrentUserId(), ct));

    /// <summary>שליחה חוזרת של המייל לקביעת סיסמה (D67). 200 עם המנהל; 403; 404 כשהוא כבר לא מנהל; 422 כשיש לו סיסמה.</summary>
    [HttpPost("{id:int}/invite")]
    public async Task<IActionResult> ResendInvite(int id, CancellationToken ct) =>
        ToActionResult(await users.ResendInviteAsync(id, CurrentUserId(), ct));

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult(AdminUserResult result) => result switch
    {
        AdminUserResult.Success s => Ok(s.User),
        AdminUserResult.NotFound => Problem(statusCode: StatusCodes.Status404NotFound, title: "המנהל לא נמצא."),
        AdminUserResult.Forbidden => Problem(statusCode: StatusCodes.Status403Forbidden, title: "אין לך עוד הרשאת ניהול."),
        AdminUserResult.Invalid i => Invalid(i.Field, i.Message),
        _ => throw new InvalidOperationException("Unhandled admin user result."),
    };

    /// <summary>422 בפורמט ProblemDetails, עם השדה (errors), כמו בשגיאות קלט.</summary>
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

    /// <summary>המזהה של המנהלת המחוברת, מהעוגייה.</summary>
    private int CurrentUserId() => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
