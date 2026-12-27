using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Startup;
using Store.BL.Dtos.Account;
using Store.BL.Results;
using Store.BL.Services.Account;

namespace Store.Api.Controllers;

/// <summary>
/// האזור האישי (F19, F21, D44): הפרטים, הכתובת השמורה שממולאת בקופה, והחלפת מייל באישור מהכתובת החדשה. למשתמש מחובר,
/// חוץ מאישור החלפת המייל, שנפתח מהקישור במייל.
/// </summary>
[ApiController]
[Route("api/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountProfileController(IAccountProfileService profiles, IAccountService accounts) : ControllerBase
{
    /// <summary>הפרטים והכתובת (לאזור האישי, ולמילוי טופס הקופה). 200, או 401.</summary>
    [HttpGet("profile")]
    [Authorize]
    public async Task<ActionResult<AccountProfileDto>> Get(CancellationToken ct) =>
        await profiles.GetAsync(User, ct) is { } profile ? Ok(profile) : Unauthorized();

    /// <summary>עדכון שם וטלפון. 200 עם הפרטים; 400; 401.</summary>
    [HttpPut("profile")]
    [Authorize]
    public async Task<IActionResult> Update(UpdateProfileRequest request, CancellationToken ct) =>
        ToActionResult(await profiles.UpdateAsync(User, request, ct));

    /// <summary>שמירת הכתובת. 200 עם הפרטים; 400; 401.</summary>
    [HttpPut("address")]
    [Authorize]
    public async Task<IActionResult> SaveAddress(SaveAddressRequest request, CancellationToken ct) =>
        ToActionResult(await profiles.SaveAddressAsync(User, request, ct));

    /// <summary>מחיקת הכתובת. 200 עם הפרטים; 401.</summary>
    [HttpDelete("address")]
    [Authorize]
    public async Task<IActionResult> DeleteAddress(CancellationToken ct) =>
        ToActionResult(await profiles.DeleteAddressAsync(User, ct));

    /// <summary>
    /// בקשה להחלפת מייל: קישור אישור נשלח לכתובת החדשה. 202; 400; 401; 403 לחשבון ניהול (מחליפים דרך ניהול המנהלים);
    /// 409 כשהכתובת כבר של חשבון אחר; 429 אחרי 3 בקשות בשעה.
    /// </summary>
    [HttpPost("email-change")]
    [Authorize]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<IActionResult> RequestEmailChange(RequestEmailChangeRequest request, CancellationToken ct) =>
        await profiles.RequestEmailChangeAsync(User, request, ct) switch
        {
            ProfileResult.Success => Accepted(),
            var other => ToActionResult(other),
        };

    /// <summary>
    /// אישור החלפת המייל מהקישור. 204; 400 לקישור לא תקין, ישן או שהוחלף; 409 כשהכתובת נתפסה בינתיים. אחרי האישור
    /// נכנסים מחדש עם המייל החדש.
    /// </summary>
    [HttpPost("email-change/confirm")]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<IActionResult> ConfirmEmailChange(ConfirmEmailChangeRequest request, CancellationToken ct) =>
        await profiles.ConfirmEmailChangeAsync(request, ct) switch
        {
            ProfileResult.Success => NoContent(),
            var other => ToActionResult(other),
        };

    /// <summary>
    /// מחיקת החשבון של המשתמש המחובר, עם הסיסמה (D81). 204 ויציאה מהחשבון; 400 לסיסמה שגויה; 401; 403 לחשבון ניהול;
    /// 409 כשיש הזמנה בתהליך; 429 כשהחשבון ננעל.
    /// </summary>
    [HttpPost("delete")]
    [Authorize]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<IActionResult> DeleteAccount(DeleteAccountRequest request, CancellationToken ct)
    {
        var result = await profiles.DeleteAccountAsync(User, request, ct);
        if (result is not ProfileResult.Success)
        {
            return result is ProfileResult.AdminNotAllowed
                ? Problem(statusCode: StatusCodes.Status403Forbidden,
                    title: "חשבון ניהול לא נמחק מכאן. קודם מסירים את הרשאת הניהול בממשק הניהול.")
                : ToActionResult(result);
        }

        await accounts.LogoutAsync();
        return NoContent();
    }

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult(ProfileResult result) => result switch
    {
        ProfileResult.Success s => Ok(s.Profile),
        ProfileResult.NotFound => Unauthorized(),
        ProfileResult.EmailTaken => Problem(statusCode: StatusCodes.Status409Conflict, title: "כבר קיים חשבון עם כתובת המייל הזו."),
        ProfileResult.InvalidToken => Problem(statusCode: StatusCodes.Status400BadRequest,
            title: "הקישור אינו תקין או שפג תוקפו. אפשר לבקש קישור חדש."),
        ProfileResult.AdminNotAllowed => Problem(statusCode: StatusCodes.Status403Forbidden,
            title: "את המייל של חשבון ניהול מחליפים דרך ניהול המנהלים."),
        ProfileResult.TooManyRequests => Problem(statusCode: StatusCodes.Status429TooManyRequests,
            title: "נשלחו כבר כמה בקשות בשעה האחרונה. אפשר לנסות שוב מאוחר יותר."),
        ProfileResult.WrongPassword => Problem(statusCode: StatusCodes.Status400BadRequest, title: "הסיסמה שגויה."),
        ProfileResult.LockedOut => Problem(statusCode: StatusCodes.Status429TooManyRequests,
            title: "הוזנו יותר מדי סיסמאות שגויות. אפשר לנסות שוב בעוד 15 דקות."),
        ProfileResult.OrderInProgress => Problem(statusCode: StatusCodes.Status409Conflict,
            title: "יש לך הזמנה בתהליך. אפשר למחוק את החשבון אחרי שההזמנה תימסר."),
        _ => throw new InvalidOperationException("Unhandled profile result."),
    };
}
