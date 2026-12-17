using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Startup;
using Store.BL.Dtos.Account;
using Store.BL.Results;
using Store.BL.Services.Account;

namespace Store.Api.Controllers;

/// <summary>הרשמה, התחברות, קוד אימות, התנתקות ואיפוס סיסמה. ההתחברות נשמרת בעוגייה מאובטחת.</summary>
[ApiController]
[Route("api/account")]
public sealed class AccountController(IAccountService accountService) : ControllerBase
{
    private const string InvalidLoginTitle = "המייל או הסיסמה שגויים, או שהחשבון ננעל זמנית.";
    private const string BotCheckMessage = "יש לאשר שאינך רובוט ולנסות שוב.";

    /// <summary>
    /// 401 להתחברות שנכשלה. requiresBotCheck = true: מעכשיו צריך להציג את הווידג'ט של Turnstile ולשלוח את הטוקן (D43).
    /// </summary>
    private ObjectResult LoginProblem(string title, bool requiresBotCheck)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status401Unauthorized, title);
        problem.Extensions["requiresBotCheck"] = requiresBotCheck;
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status401Unauthorized, ContentTypes = { "application/problem+json" } };
    }

    /// <summary>כתובת ה-IP של הלקוח, לבדיקת Turnstile.</summary>
    private string? RemoteIp() => HttpContext.Connection.RemoteIpAddress?.ToString();

    /// <summary>הרשמת לקוח חדש. 200 עם המשתמש, 409 כשהמייל כבר רשום, 400 לקלט לא תקין.</summary>
    [HttpPost("register")]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<ActionResult<CurrentUserDto>> Register(RegisterRequest request, CancellationToken ct)
    {
        return await accountService.RegisterAsync(request, RemoteIp(), ct) switch
        {
            RegisterResult.Success s => Ok(s.User),
            RegisterResult.EmailTaken => Problem(statusCode: StatusCodes.Status409Conflict,
                title: "כבר קיים חשבון עם כתובת המייל הזו."),
            RegisterResult.BotCheckFailed => ValidationProblem(new ValidationProblemDetails(
                new Dictionary<string, string[]> { [nameof(RegisterRequest.TurnstileToken)] = [BotCheckMessage] })),
            _ => throw new InvalidOperationException("Unhandled register result."),
        };
    }

    /// <summary>
    /// התחברות. 200 עם המשתמש, או 200 עם requiresTwoFactor כשנשלח קוד במייל. 401 עם הודעה אחת לסיסמה שגויה ולנעילה,
    /// כדי לא לגלות אם המייל רשום.
    /// </summary>
    [HttpPost("login")]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        return await accountService.LoginAsync(request, RemoteIp(), ct) switch
        {
            LoginResult.Success s => Ok(new LoginResponse(false, s.User)),
            LoginResult.RequiresTwoFactor => Ok(new LoginResponse(true, null)),
            LoginResult.InvalidCredentials { RequiresBotCheck: true } or LoginResult.BotCheckRequired =>
                LoginProblem(InvalidLoginTitle, requiresBotCheck: true),
            LoginResult.InvalidCredentials or LoginResult.LockedOut => LoginProblem(InvalidLoginTitle, requiresBotCheck: false),
            _ => throw new InvalidOperationException("Unhandled login result."),
        };
    }

    /// <summary>השלב השני של התחברות המנהלת: הקוד מהמייל. 200 עם המשתמש, 401 לקוד שגוי או לנעילה.</summary>
    [HttpPost("login/two-factor")]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<ActionResult<CurrentUserDto>> TwoFactor(TwoFactorRequest request, CancellationToken ct)
    {
        return await accountService.VerifyTwoFactorAsync(request, ct) switch
        {
            TwoFactorResult.Success s => Ok(s.User),
            TwoFactorResult.InvalidCode or TwoFactorResult.LockedOut =>
                Problem(statusCode: StatusCodes.Status401Unauthorized, title: "הקוד שגוי או שפג תוקפו."),
            _ => throw new InvalidOperationException("Unhandled two-factor result."),
        };
    }

    /// <summary>התנתקות. מחזיר 204 גם אם המשתמש לא היה מחובר.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await accountService.LogoutAsync();
        return NoContent();
    }

    /// <summary>המשתמש המחובר. 401 אם אין התחברות.</summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<CurrentUserDto>> Me(CancellationToken ct)
    {
        var user = await accountService.GetCurrentUserAsync(User, ct);
        return user is null ? Unauthorized() : Ok(user);
    }

    /// <summary>בקשה לקישור איפוס סיסמה. תמיד 202, גם כשהמייל לא רשום.</summary>
    [HttpPost("forgot-password")]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await accountService.ForgotPasswordAsync(request, ct);
        return Accepted();
    }

    /// <summary>סיסמה חדשה לפי הקישור מהמייל. 204 בהצלחה, 400 לקישור לא תקין או לסיסמה חלשה.</summary>
    [HttpPost("reset-password")]
    [EnableRateLimiting(RateLimitingStartup.AuthPolicy)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        return await accountService.ResetPasswordAsync(request, ct) switch
        {
            ResetPasswordResult.Success => NoContent(),
            ResetPasswordResult.InvalidToken => Problem(statusCode: StatusCodes.Status400BadRequest,
                title: "הקישור לאיפוס הסיסמה אינו תקין או שפג תוקפו. בקשו קישור חדש."),
            _ => throw new InvalidOperationException("Unhandled reset result."),
        };
    }
}
