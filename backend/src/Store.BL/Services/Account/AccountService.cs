using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Domain;
using Store.BL.Dtos.Account;
using Store.BL.Results;
using Store.BL.Services.Email;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.External.Turnstile;
using Store.DAL.Repositories;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.BL.Services.Account;

/// <summary>הרשמה, התחברות (כולל קוד אימות למנהלת), התנתקות ואיפוס סיסמה (F19, F35, R11).</summary>
public interface IAccountService
{
    /// <summary>רושם לקוח חדש ומחבר אותו, אחרי בדיקת בוטים (Turnstile). remoteIp = כתובת הלקוח, לבדיקה.</summary>
    Task<RegisterResult> RegisterAsync(RegisterRequest request, string? remoteIp, CancellationToken ct);

    /// <summary>
    /// בודק מייל וסיסמה; אחרי 3 ניסיונות שגויים לחשבון גם בדיקת בוטים. למנהלת שולח קוד אימות במייל ומחזיר
    /// RequiresTwoFactor.
    /// </summary>
    Task<LoginResult> LoginAsync(LoginRequest request, string? remoteIp, CancellationToken ct);

    /// <summary>משלים התחברות שממתינה לקוד אימות.</summary>
    Task<TwoFactorResult> VerifyTwoFactorAsync(TwoFactorRequest request, CancellationToken ct);

    /// <summary>מנתק את המשתמש ומוחק את עוגיות ההתחברות.</summary>
    Task LogoutAsync();

    /// <summary>מחזיר את המשתמש המחובר, או null אם אין.</summary>
    Task<CurrentUserDto?> GetCurrentUserAsync(ClaimsPrincipal principal, CancellationToken ct);

    /// <summary>שולח קישור איפוס סיסמה אם המייל קיים. לא מגלה אם המייל רשום.</summary>
    Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct);

    /// <summary>מחליף סיסמה לפי הטוקן מהקישור.</summary>
    Task<ResetPasswordResult> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);
}

/// <summary>
/// מימוש מעל ASP.NET Core Identity. הסיסמאות נשמרות כ-Hash, החשבון ננעל אחרי 5 ניסיונות כושלים,
/// ומנהלת תמיד נכנסת עם קוד שנשלח למייל שלה.
/// </summary>
public sealed class AccountService(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    IEmailOutbox emailOutbox,
    ITransactionRunner transactions,
    ITurnstileVerifier turnstile,
    ILoginAttemptTracker loginAttempts,
    IOptions<StoreOptions> storeOptions,
    IValidator<RegisterRequest> registerValidator,
    IValidator<LoginRequest> loginValidator,
    IValidator<TwoFactorRequest> twoFactorValidator,
    IValidator<ForgotPasswordRequest> forgotValidator,
    IValidator<ResetPasswordRequest> resetValidator,
    ILogger<AccountService> logger) : IAccountService
{
    /// <summary>
    /// יוצר לקוח בתפקיד Customer ומחבר אותו לעוגייה עד סגירת הדפדפן. היצירה והתפקיד נשמרים בטרנזקציה אחת.
    /// מייל קיים מחזיר EmailTaken, והודעה ברורה ללקוח (D20).
    /// </summary>
    public async Task<RegisterResult> RegisterAsync(RegisterRequest request, string? remoteIp, CancellationToken ct)
    {
        await registerValidator.EnsureValidAsync(request, ct);
        var email = request.Email.Trim();

        // בוט שנכשל לא יוצר חשבון. Cloudflare לא זמין, או אין מפתח (פיתוח): לא חוסמים לקוח אמיתי (כמו בפניות, D33).
        if (await turnstile.VerifyAsync(request.TurnstileToken, remoteIp, ct) == TurnstileOutcome.Failed)
        {
            logger.LogInformation("Registration rejected by the bot check");
            return new RegisterResult.BotCheckFailed();
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return new RegisterResult.EmailTaken();
        }

        var (user, created) = await transactions.RunAsync(async _ =>
        {
            var newUser = new AppUser
            {
                UserName = email,
                Email = email,
                FullName = request.FullName.Trim(),
                PhoneNumber = PhoneNumbers.Normalize(request.Phone),
            };

            var result = await userManager.CreateAsync(newUser, request.Password);
            if (result.Succeeded)
            {
                // חריגה כאן מבטלת את הטרנזקציה, כך שלא נשאר משתמש בלי תפקיד.
                var roleAdded = await userManager.AddToRoleAsync(newUser, AuthConstants.CustomerRole);
                if (!roleAdded.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Failed to add the customer role: {string.Join(", ", roleAdded.Errors.Select(e => e.Code))}");
                }
            }

            return (newUser, result);
        }, ct);

        if (!created.Succeeded)
        {
            if (created.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            {
                return new RegisterResult.EmailTaken();
            }

            throw ToValidationException(created, nameof(RegisterRequest.Password));
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        logger.LogInformation("Customer {UserId} registered", user.Id);

        return new RegisterResult.Success(ToDto(user, isAdmin: false));
    }

    /// <summary>
    /// בודק סיסמה עם נעילה אחרי כישלונות. כשנדרש קוד אימות, Identity שומר עוגייה זמנית עם מזהה המשתמש,
    /// וכאן נוצר הקוד ונכנס לתור המיילים.
    /// </summary>
    public async Task<LoginResult> LoginAsync(LoginRequest request, string? remoteIp, CancellationToken ct)
    {
        await loginValidator.EnsureValidAsync(request, ct);
        var email = request.Email.Trim();

        // כל ניסיון נספר לפי המייל, עוד לפני בדיקת הסיסמה ובלי קשר לשאלה אם יש חשבון כזה (D43): מהניסיון הרביעי הסיסמה
        // נבדקת רק עם בדיקת בוטים, כך שבוט שמנחש סיסמאות או מנסה לנעול את המנהלת נעצר לפני שהניסיון נספר בנעילה, ומייל
        // רשום ולא רשום מקבלים בדיוק אותה תשובה. הספירה אטומית, ולכן גם בקשות במקביל לא עוקפות את הסף. Cloudflare לא
        // זמין: לא חוסמים.
        var normalizedEmail = email.ToUpperInvariant();
        var attempt = loginAttempts.Register(normalizedEmail);
        if (attempt > BotCheckAfterFailures
            && await turnstile.VerifyAsync(request.TurnstileToken, remoteIp, ct) == TurnstileOutcome.Failed)
        {
            return new LoginResult.BotCheckRequired();
        }

        var result = await signInManager.PasswordSignInAsync(email, request.Password, request.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            loginAttempts.Reset(normalizedEmail);
            var user = await userManager.FindByNameAsync(email);
            return new LoginResult.Success(ToDto(user!, isAdmin: false));
        }

        if (result.RequiresTwoFactor)
        {
            loginAttempts.Reset(normalizedEmail);
            var user = await userManager.FindByNameAsync(email);
            await SendTwoFactorCodeAsync(user!, ct);
            return new LoginResult.RequiresTwoFactor();
        }

        if (result.IsLockedOut)
        {
            logger.LogWarning("Login blocked: account locked out");
            return new LoginResult.LockedOut();
        }

        return new LoginResult.InvalidCredentials(attempt >= BotCheckAfterFailures);
    }

    /// <summary>מספר הניסיונות למייל (בלי הצלחה, ב-15 דקות) שאחריו ההתחברות דורשת בדיקת בוטים.</summary>
    public const int BotCheckAfterFailures = 3;

    /// <summary>בודק את הקוד מול המשתמש שבעוגייה הזמנית. קוד שגוי נספר לנעילה, כמו סיסמה שגויה.</summary>
    public async Task<TwoFactorResult> VerifyTwoFactorAsync(TwoFactorRequest request, CancellationToken ct)
    {
        await twoFactorValidator.EnsureValidAsync(request, ct);

        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return new TwoFactorResult.InvalidCode();
        }

        var result = await signInManager.TwoFactorSignInAsync(
            TokenOptions.DefaultEmailProvider, request.Code, request.RememberMe, rememberClient: false);

        if (result.Succeeded)
        {
            var isAdmin = await userManager.IsInRoleAsync(user, AuthConstants.AdminRole);
            logger.LogInformation("User {UserId} completed two-factor sign-in", user.Id);
            return new TwoFactorResult.Success(ToDto(user, isAdmin));
        }

        return result.IsLockedOut ? new TwoFactorResult.LockedOut() : new TwoFactorResult.InvalidCode();
    }

    /// <summary>מוחק את עוגיות ההתחברות.</summary>
    public Task LogoutAsync() => signInManager.SignOutAsync();

    /// <summary>טוען את המשתמש לפי העוגייה. IsAdmin רק כשהכניסה עברה קוד אימות, בדיוק כמו ה-Policy של הניהול.</summary>
    public async Task<CurrentUserDto?> GetCurrentUserAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var user = await userManager.GetUserAsync(principal);
        return user is null ? null : ToDto(user, AuthConstants.HasAdminAccess(principal));
    }

    /// <summary>
    /// אם המייל רשום, מכניס לתור מייל עם קישור לבחירת סיסמה. מחזיר תמיד בלי הבדל, כדי שאי אפשר יהיה לבדוק אילו מיילים רשומים.
    /// </summary>
    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        await forgotValidator.EnsureValidAsync(request, ct);

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user?.Email is null)
        {
            logger.LogInformation("Password reset requested for an unknown email");
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var url = $"{storeOptions.Value.PublicBaseUrl.TrimEnd('/')}/account/reset-password" +
                  $"?uid={user.Id}&token={Uri.EscapeDataString(token)}";

        await emailOutbox.EnqueueAsync(user.Email, EmailTemplateNames.PasswordReset,
            new Dictionary<string, string> { ["name"] = user.FullName, ["url"] = url }, ct);
        logger.LogInformation("Password reset email queued for user {UserId}", user.Id);
    }

    /// <summary>
    /// מחליף סיסמה לפי הטוקן ומשחרר נעילה. Identity מחליף גם את ה-SecurityStamp, כך שעוגיות ישנות בדפדפנים אחרים מתבטלות.
    /// </summary>
    public async Task<ResetPasswordResult> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        await resetValidator.EnsureValidAsync(request, ct);

        var user = await userManager.FindByIdAsync(request.UserId.ToString());
        if (user is null)
        {
            return new ResetPasswordResult.InvalidToken();
        }

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "InvalidToken"))
            {
                return new ResetPasswordResult.InvalidToken();
            }

            throw ToValidationException(result, nameof(ResetPasswordRequest.NewPassword));
        }

        await userManager.ResetAccessFailedCountAsync(user);
        await userManager.SetLockoutEndDateAsync(user, null);
        logger.LogInformation("User {UserId} reset the password", user.Id);

        return new ResetPasswordResult.Success();
    }

    /// <summary>יוצר קוד אימות של 6 ספרות ומכניס אותו לתור המיילים של המשתמש.</summary>
    private async Task SendTwoFactorCodeAsync(AppUser user, CancellationToken ct)
    {
        var code = await userManager.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider);
        await emailOutbox.EnqueueAsync(user.Email!, EmailTemplateNames.TwoFactorCode,
            new Dictionary<string, string> { ["name"] = user.FullName, ["code"] = code }, ct);
        logger.LogInformation("Two-factor code queued for user {UserId}", user.Id);
    }

    /// <summary>
    /// ממיר שגיאות Identity לשגיאות קלט בעברית: שגיאות סיסמה לשדה הסיסמה, וכל השאר (מייל, שם משתמש) לשדה המייל.
    /// </summary>
    private static ValidationException ToValidationException(IdentityResult result, string passwordField) =>
        new(result.Errors
            .GroupBy(e => e.Code.StartsWith("Password", StringComparison.Ordinal) ? passwordField : nameof(RegisterRequest.Email))
            .ToDictionary(g => g.Key, g => g.Select(IdentityErrorMessages.ToHebrew).Distinct().ToArray()));

    /// <summary>ממיר משתמש ל-DTO שחוזר ללקוח.</summary>
    private static CurrentUserDto ToDto(AppUser user, bool isAdmin) =>
        new(user.Id, user.FullName, user.Email ?? "", user.PhoneNumber, isAdmin);
}
