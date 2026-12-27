using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Domain;
using Store.BL.Dtos.Account;
using Store.BL.Results;
using Store.BL.Services.Email;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Account;

/// <summary>
/// האזור האישי של לקוח (T-37, F19, F21, D44): הפרטים, הכתובת השמורה שממולאת בקופה, והחלפת מייל עם קישור אישור לכתובת
/// החדשה והודעה לכתובת הישנה. החלפת סיסמה רק דרך "שכחתי סיסמה".
/// </summary>
public interface IAccountProfileService
{
    /// <summary>הפרטים והכתובת של המשתמש המחובר, או null כשהחשבון כבר לא קיים.</summary>
    Task<AccountProfileDto?> GetAsync(ClaimsPrincipal principal, CancellationToken ct);

    /// <summary>מעדכן שם וטלפון. קלט לא תקין זורק ValidationException.</summary>
    Task<ProfileResult> UpdateAsync(ClaimsPrincipal principal, UpdateProfileRequest request, CancellationToken ct);

    /// <summary>שומר את הכתובת (יוצר או מחליף). קלט לא תקין זורק ValidationException.</summary>
    Task<ProfileResult> SaveAddressAsync(ClaimsPrincipal principal, SaveAddressRequest request, CancellationToken ct);

    /// <summary>מוחק את הכתובת השמורה.</summary>
    Task<ProfileResult> DeleteAddressAsync(ClaimsPrincipal principal, CancellationToken ct);

    /// <summary>
    /// שולח קישור אישור לכתובת החדשה ושומר אותה כממתינה (בקשה חדשה מבטלת קישורים קודמים). EmailTaken כשהכתובת של חשבון
    /// אחר; AdminNotAllowed לחשבון ניהול; TooManyRequests אחרי 3 בקשות בשעה. המייל הנוכחי לא משתנה עד האישור.
    /// </summary>
    Task<ProfileResult> RequestEmailChangeAsync(ClaimsPrincipal principal, RequestEmailChangeRequest request, CancellationToken ct);

    /// <summary>
    /// מחליף את המייל ואת שם המשתמש בעדכון אחד, לפי הטוקן מהקישור, רק לכתובת הממתינה האחרונה. InvalidToken לקישור שגוי,
    /// ישן או שהוחלף; EmailTaken כשבינתיים נרשם חשבון אחר עם הכתובת. אחרי ההחלפה נשלחת הודעה לכתובת הישנה, וכל העוגיות
    /// של החשבון מתבטלות.
    /// </summary>
    Task<ProfileResult> ConfirmEmailChangeAsync(ConfirmEmailChangeRequest request, CancellationToken ct);

    /// <summary>
    /// מוחק את החשבון של המשתמש המחובר אחרי בדיקת הסיסמה (D81). WrongPassword / LockedOut לסיסמה; AdminNotAllowed לחשבון
    /// ניהול; OrderInProgress כשיש הזמנה פעילה. ההזמנות נשארות בלי קשר לחשבון; הכתובת והסל נמחקים.
    /// </summary>
    Task<ProfileResult> DeleteAccountAsync(ClaimsPrincipal principal, DeleteAccountRequest request, CancellationToken ct);
}

/// <summary>מימוש מעל Identity וה-Repository של הכתובות. בלוג רק מזהים.</summary>
public sealed class AccountProfileService(
    UserManager<AppUser> userManager,
    IUserAddressRepository addresses,
    IOrderRepository orders,
    IEmailOutbox emailOutbox,
    IEmailChangeThrottle throttle,
    IOptions<StoreOptions> storeOptions,
    IValidator<UpdateProfileRequest> profileValidator,
    IValidator<SaveAddressRequest> addressValidator,
    IValidator<RequestEmailChangeRequest> emailValidator,
    IValidator<ConfirmEmailChangeRequest> confirmValidator,
    IValidator<DeleteAccountRequest> deleteValidator,
    ILogger<AccountProfileService> logger) : IAccountProfileService
{
    /// <summary>המשתמש לפי העוגייה, והכתובת שלו.</summary>
    public async Task<AccountProfileDto?> GetAsync(ClaimsPrincipal principal, CancellationToken ct) =>
        await userManager.GetUserAsync(principal) is { } user ? await ToDtoAsync(user, ct) : null;

    /// <summary>הטלפון נשמר בספרות בלבד, כמו בהרשמה.</summary>
    public async Task<ProfileResult> UpdateAsync(ClaimsPrincipal principal, UpdateProfileRequest request, CancellationToken ct)
    {
        await profileValidator.EnsureValidAsync(request, ct);
        if (await userManager.GetUserAsync(principal) is not { } user)
        {
            return new ProfileResult.NotFound();
        }

        user.FullName = request.FullName!.Trim();
        user.PhoneNumber = PhoneNumbers.Normalize(request.Phone);
        Ensure(await userManager.UpdateAsync(user), "update the profile");
        logger.LogInformation("User {UserId} updated the profile", user.Id);
        return new ProfileResult.Success(await ToDtoAsync(user, ct));
    }

    /// <summary>ערכים ריקים נשמרים כ-null.</summary>
    public async Task<ProfileResult> SaveAddressAsync(ClaimsPrincipal principal, SaveAddressRequest request, CancellationToken ct)
    {
        await addressValidator.EnsureValidAsync(request, ct);
        if (await userManager.GetUserAsync(principal) is not { } user)
        {
            return new ProfileResult.NotFound();
        }

        await addresses.SaveAsync(user.Id, new SavedAddressRow(request.City!.Trim(), request.Street!.Trim(), Blank(request.Floor),
            request.HasElevator, Blank(request.Notes)), ct);
        logger.LogInformation("User {UserId} saved an address", user.Id);
        return new ProfileResult.Success(await ToDtoAsync(user, ct));
    }

    /// <summary>מחיקה אחת במסד.</summary>
    public async Task<ProfileResult> DeleteAddressAsync(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (await userManager.GetUserAsync(principal) is not { } user)
        {
            return new ProfileResult.NotFound();
        }

        await addresses.DeleteAsync(user.Id, ct);
        return new ProfileResult.Success(await ToDtoAsync(user, ct));
    }

    /// <summary>
    /// טוקן של Identity שקשור לכתובת החדשה ולמצב החשבון, בתוקף שעתיים. המייל לא כולל טקסט שהמשתמש הזין (שם), כדי שאי
    /// אפשר יהיה לשלוח דרכו הודעה לכתובת זרה, ומוגבל ל-3 בקשות בשעה לחשבון.
    /// </summary>
    public async Task<ProfileResult> RequestEmailChangeAsync(ClaimsPrincipal principal, RequestEmailChangeRequest request,
        CancellationToken ct)
    {
        await emailValidator.EnsureValidAsync(request, ct);
        if (await userManager.GetUserAsync(principal) is not { } user)
        {
            return new ProfileResult.NotFound();
        }

        if (await userManager.IsInRoleAsync(user, AuthConstants.AdminRole))
        {
            return new ProfileResult.AdminNotAllowed();
        }

        var newEmail = request.NewEmail!.Trim();
        if (await userManager.FindByEmailAsync(newEmail) is { } other && other.Id != user.Id)
        {
            return new ProfileResult.EmailTaken();
        }

        if (!throttle.TryAcquire(user.Id))
        {
            return new ProfileResult.TooManyRequests();
        }

        user.PendingEmail = newEmail;
        Ensure(await userManager.UpdateAsync(user), "save the pending email");
        var token = await userManager.GenerateChangeEmailTokenAsync(user, newEmail);
        // ב-Fragment (#) ולא ב-Query: החלק הזה לא נשלח לשרת, ולכן לא נרשם בלוגים של האתר או של ה-Proxy.
        var url = $"{storeOptions.Value.PublicBaseUrl.TrimEnd('/')}/account/confirm-email" +
                  $"#uid={user.Id}&email={Uri.EscapeDataString(newEmail)}&token={Uri.EscapeDataString(token)}";
        await emailOutbox.EnqueueAsync(newEmail, EmailTemplateNames.EmailChange,
            new Dictionary<string, string> { ["url"] = url }, ct);
        logger.LogInformation("Email change link queued for user {UserId}", user.Id);
        return new ProfileResult.Success(null);
    }

    /// <summary>
    /// בודק את הטוקן בלי לשנות כלום, ואז משנה בעדכון אחד את המייל, שם המשתמש, האישור וה-SecurityStamp (כך שאין מצב ביניים
    /// של מייל חדש ושם משתמש ישן). כתובת שנתפסה במקביל (אינדקס ייחודי) = EmailTaken.
    /// </summary>
    public async Task<ProfileResult> ConfirmEmailChangeAsync(ConfirmEmailChangeRequest request, CancellationToken ct)
    {
        await confirmValidator.EnsureValidAsync(request, ct);
        var newEmail = request.NewEmail!.Trim();
        if (await userManager.FindByIdAsync(request.UserId.ToString()) is not { } user
            || !string.Equals(user.PendingEmail, newEmail, StringComparison.OrdinalIgnoreCase)
            || await userManager.IsInRoleAsync(user, AuthConstants.AdminRole)
            || !await userManager.VerifyUserTokenAsync(user, userManager.Options.Tokens.ChangeEmailTokenProvider,
                UserManager<AppUser>.GetChangeEmailTokenPurpose(newEmail), request.Token!))
        {
            return new ProfileResult.InvalidToken();
        }

        if (await userManager.FindByEmailAsync(newEmail) is { } other && other.Id != user.Id)
        {
            return new ProfileResult.EmailTaken();
        }

        var oldEmail = user.Email;
        user.Email = newEmail;
        user.UserName = newEmail;
        user.EmailConfirmed = true;
        user.PendingEmail = null;
        IdentityResult result;
        try
        {
            // UpdateSecurityStampAsync שומר הכול בעדכון אחד (כולל הנרמול של המייל ושם המשתמש), ומבטל את הטוקן ואת העוגיות.
            result = await userManager.UpdateSecurityStampAsync(user);
        }
        catch (DbUpdateException)
        {
            return new ProfileResult.EmailTaken();
        }

        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")
                ? new ProfileResult.EmailTaken()
                : throw new InvalidOperationException($"Identity failed to change the email: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }

        if (!string.IsNullOrEmpty(oldEmail))
        {
            await emailOutbox.EnqueueAsync(oldEmail, EmailTemplateNames.EmailChanged, new Dictionary<string, string>(), ct);
        }

        logger.LogInformation("User {UserId} changed the email", user.Id);
        return new ProfileResult.Success(null);
    }

    /// <summary>
    /// סיסמה שגויה נספרת לנעילה כמו בהתחברות, כדי שעוגייה גנובה לא תאפשר לנחש סיסמאות. המחיקה היא DELETE אחד: המסד
    /// מוחק את הכתובת, הסל והתפקידים (Cascade) ומנתק את ההזמנות (SetNull). פרטי ההזמנה עצמם נשמרים להובלה ולחשבונאות.
    /// מחיקה כפולה במקביל (שתי לשוניות): השנייה מקבלת NotFound.
    /// </summary>
    public async Task<ProfileResult> DeleteAccountAsync(ClaimsPrincipal principal, DeleteAccountRequest request, CancellationToken ct)
    {
        await deleteValidator.EnsureValidAsync(request, ct);
        if (await userManager.GetUserAsync(principal) is not { } user)
        {
            return new ProfileResult.NotFound();
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            return new ProfileResult.LockedOut();
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password!))
        {
            await userManager.AccessFailedAsync(user);
            return await userManager.IsLockedOutAsync(user) ? new ProfileResult.LockedOut() : new ProfileResult.WrongPassword();
        }

        await userManager.ResetAccessFailedCountAsync(user);
        if (await userManager.IsInRoleAsync(user, AuthConstants.AdminRole))
        {
            return new ProfileResult.AdminNotAllowed();
        }

        if (await orders.HasUserOrderInAsync(user.Id, OrderStatusTransitions.Active, ct))
        {
            return new ProfileResult.OrderInProgress();
        }

        var deleted = await userManager.DeleteAsync(user);
        if (deleted.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            // Another request (a second tab) deleted the account a moment ago.
            return new ProfileResult.NotFound();
        }

        Ensure(deleted, "delete the account");
        logger.LogInformation("User {UserId} deleted the account", user.Id);
        return new ProfileResult.Success(null);
    }

    /// <summary>הפרטים והכתובת.</summary>
    private async Task<AccountProfileDto> ToDtoAsync(AppUser user, CancellationToken ct)
    {
        var address = await addresses.GetAsync(user.Id, ct);
        return new AccountProfileDto(user.FullName, user.Email ?? "", user.PhoneNumber,
            address is null ? null : new SavedAddressDto(address.City, address.Street, address.Floor, address.HasElevator, address.Notes));
    }

    /// <summary>פעולת Identity שנכשלה היא באג, לא קלט של הלקוח.</summary>
    private static void Ensure(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Identity failed to {action}: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }
    }

    /// <summary>טקסט בלי רווחים מסביב, או null כשהוא ריק.</summary>
    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>מגבלת בקשות להחלפת מייל לכל חשבון (D44): עד 3 בשעה, בזיכרון השרת (שרת אחד, D8).</summary>
public interface IEmailChangeThrottle
{
    /// <summary>רושם בקשה ומחזיר false כשכבר היו 3 בשעה האחרונה.</summary>
    bool TryAcquire(int userId);
}

/// <summary>מימוש עם מילון ונעילה.</summary>
public sealed class EmailChangeThrottle(TimeProvider clock) : IEmailChangeThrottle
{
    public const int MaxPerHour = 3;
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);
    private readonly Dictionary<int, List<DateTimeOffset>> _requests = [];
    private readonly Lock _lock = new();

    /// <summary>מוחק בקשות ישנות משעה, ובודק כמה נשארו.</summary>
    public bool TryAcquire(int userId)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (!_requests.TryGetValue(userId, out var times))
            {
                _requests[userId] = times = [];
            }

            times.RemoveAll(t => now - t > Window);
            if (times.Count >= MaxPerHour)
            {
                return false;
            }

            times.Add(now);
            return true;
        }
    }
}
