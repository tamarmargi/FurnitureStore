using System.Data;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.BL.Dtos.Account;
using Store.BL.Results;
using Store.BL.Services.ChangeLog;
using Store.BL.Services.Email;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Account;

/// <summary>
/// משתמשי הניהול (T-48, F35, D42): רשימה, הוספה עם מייל לקביעת סיסמה, הסרת הרשאת הניהול, וביטול נעילה עם ניתוק מכל
/// המכשירים. יש תפקיד אחד, מנהל, עם גישה מלאה.
/// </summary>
public interface IAdminUserService
{
    /// <summary>כל המנהלים לפי שם. currentUserId = המנהל המחובר.</summary>
    Task<IReadOnlyList<AdminUserDto>> ListAsync(int currentUserId, CancellationToken ct);

    /// <summary>
    /// מוסיף מנהל: חשבון חדש בלי סיסמה, או לקוח קיים שמקבל הרשאה; בשני המקרים נשלח מייל עם קישור לקביעת סיסמה. מנהל שכבר
    /// קיים ועוד לא קבע סיסמה מקבל את המייל שוב (שליחה חוזרת); מנהל עם סיסמה = 422. 403 כשהמחובר כבר לא מנהל. קלט לא
    /// תקין זורק ValidationException.
    /// </summary>
    Task<AdminUserResult> AddAsync(AddAdminUserRequest request, int currentUserId, CancellationToken ct);

    /// <summary>
    /// מסיר את הרשאת הניהול. החשבון נשאר כלקוח רגיל ומתנתק מכל המכשירים. 404; 403; 422 בהסרה עצמית או של המנהל האחרון.
    /// </summary>
    Task<AdminUserResult> RemoveAsync(int userId, int currentUserId, CancellationToken ct);

    /// <summary>מבטל נעילה אחרי ניסיונות שגויים ומנתק את המנהל מכל המכשירים (בתוך 5 דקות). 404; 403.</summary>
    Task<AdminUserResult> UnlockAndSignOutAsync(int userId, int currentUserId, CancellationToken ct);

    /// <summary>
    /// שולח שוב את המייל לקביעת סיסמה למנהל שעוד לא קבע סיסמה (D67). לא מעניק הרשאה: מי שכבר לא מנהל = 404. 403; 422
    /// כשהסיסמה כבר נקבעה.
    /// </summary>
    Task<AdminUserResult> ResendInviteAsync(int userId, int currentUserId, CancellationToken ct);
}

/// <summary>
/// מימוש מעל ASP.NET Core Identity. כל שינוי בודק קודם במסד שהמחובר עדיין מנהל: העוגייה נבדקת מחדש רק כל 5 דקות, ומנהל
/// שהוסר לא יחזיר לעצמו הרשאה בזמן הזה. בלוג רק מזהים, בלי מיילים ושמות.
/// </summary>
public sealed class AdminUserService(
    UserManager<AppUser> userManager,
    IEmailOutbox emailOutbox,
    ITransactionRunner transactions,
    IOptions<StoreOptions> storeOptions,
    IValidator<AddAdminUserRequest> addValidator,
    IChangeRecorder changeRecorder,
    ILogger<AdminUserService> logger) : IAdminUserService
{
    private const string AlreadyAdminMessage = "המייל הזה כבר שייך למנהל.";

    /// <summary>שאילתה אחת דרך Identity.</summary>
    public async Task<IReadOnlyList<AdminUserDto>> ListAsync(int currentUserId, CancellationToken ct) =>
        (await userManager.GetUsersInRoleAsync(AuthConstants.AdminRole))
            .OrderBy(u => u.FullName, StringComparer.CurrentCulture).ThenBy(u => u.Id)
            .Select(u => ToDto(u, currentUserId))
            .ToList();

    /// <summary>
    /// בטרנזקציה אחת: יצירה (או הלקוח הקיים), אישור המייל, הפעלת קוד אימות בכניסה, ותפקיד המנהל. לקוח שהמייל שלו לא אומת
    /// מאבד את הסיסמה שבחר, כדי שרק בעל המייל יקבע סיסמה מהקישור. ה-SecurityStamp מתחדש, כדי שלקוח שהיה מחובר ייכנס מחדש
    /// עם קוד. אחר כך המייל לקביעת הסיסמה נכנס לתור.
    /// </summary>
    public async Task<AdminUserResult> AddAsync(AddAdminUserRequest request, int currentUserId, CancellationToken ct)
    {
        await addValidator.EnsureValidAsync(request, ct);
        var email = request.Email!.Trim();

        AdminUserResult result;
        var resent = false;
        try
        {
            result = await transactions.RunAsync<AdminUserResult>(async _ =>
            {
                transactions.ClearTracking();
                resent = false;
                if (await FindAdminAsync(currentUserId) is null)
                {
                    return new AdminUserResult.Forbidden();
                }

                var user = await userManager.FindByEmailAsync(email);
                if (user is not null && await userManager.IsInRoleAsync(user, AuthConstants.AdminRole))
                {
                    // מנהל שעוד לא קבע סיסמה (למשל הקישור פג): שולחים את המייל שוב.
                    resent = user.PasswordHash is null;
                    return user.PasswordHash is null
                        ? new AdminUserResult.Success(ToDto(user, currentUserId))
                        : new AdminUserResult.Invalid(nameof(request.Email), AlreadyAdminMessage);
                }

                if (user is null)
                {
                    user = new AppUser { UserName = email, Email = email, FullName = request.FullName!.Trim(), CreatedAt = DateTime.UtcNow };
                    Ensure(await userManager.CreateAsync(user), "create admin user");
                    Ensure(await userManager.AddToRoleAsync(user, AuthConstants.CustomerRole), "add customer role");
                }
                else if (!user.EmailConfirmed && user.PasswordHash is not null)
                {
                    Ensure(await userManager.RemovePasswordAsync(user), "remove unconfirmed password");
                }

                user.FullName = request.FullName!.Trim();
                user.EmailConfirmed = true;
                user.TwoFactorEnabled = true;
                Ensure(await userManager.UpdateAsync(user), "update admin user");
                Ensure(await userManager.AddToRoleAsync(user, AuthConstants.AdminRole), "add admin role");
                Ensure(await userManager.UpdateSecurityStampAsync(user), "refresh security stamp");
                return new AdminUserResult.Success(ToDto(user, currentUserId));
            }, ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or DuplicateException)
        {
            // הוספה כפולה במקביל (לחיצה כפולה): השנייה נתקלת במייל או בתפקיד שהראשונה כבר שמרה.
            transactions.ClearTracking();
            return new AdminUserResult.Invalid(nameof(request.Email), AlreadyAdminMessage);
        }

        if (result is AdminUserResult.Success success)
        {
            await QueueInviteAsync((await userManager.FindByIdAsync(success.User.Id.ToString()))!, currentUserId, ct);
            await RecordAsync(success.User, resent ? ChangeLogActions.InviteResent : ChangeLogActions.Invited, ct);
        }

        return result;
    }

    /// <summary>רק למנהל קיים בלי סיסמה; לא משנה שום הרשאה, ולכן גם רשימה ישנה לא תחזיר מנהל שהוסר.</summary>
    public async Task<AdminUserResult> ResendInviteAsync(int userId, int currentUserId, CancellationToken ct)
    {
        if (await FindAdminAsync(currentUserId) is null)
        {
            return new AdminUserResult.Forbidden();
        }

        var user = await FindAdminAsync(userId);
        if (user is null)
        {
            return new AdminUserResult.NotFound();
        }

        if (user.PasswordHash is not null)
        {
            return new AdminUserResult.Invalid("id", "המנהל כבר קבע סיסמה. אם שכח אותה, אפשר להשתמש ב\"שכחתי סיסמה\".");
        }

        await QueueInviteAsync(user, currentUserId, ct);
        var dto = ToDto(user, currentUserId);
        await RecordAsync(dto, ChangeLogActions.InviteResent, ct);
        return new AdminUserResult.Success(dto);
    }

    /// <summary>
    /// רושם ביומן פעולה על משתמש ניהול שכבר בוצעה (D70): השם והמייל שלו. ב-Identity השמירה נעשית בתוך הפעולה, ולכן
    /// הרשומה נשמרת מיד אחריה.
    /// </summary>
    private async Task RecordAsync(AdminUserDto user, string action, CancellationToken ct)
    {
        IReadOnlyList<(string Label, string? Value)> fields = [("שם", user.FullName), ("מייל", user.Email)];
        changeRecorder.Record(ChangeLogTypes.AdminUser, user.Id, user.FullName, action,
            action == ChangeLogActions.Removed ? FieldChanges.Between(fields, null) : FieldChanges.Between(null, fields));
        await changeRecorder.SaveAsync(ct);
    }

    /// <summary>מייל עם קישור לקביעת סיסמה (מנגנון איפוס הסיסמה, D21), לתור. בלוג רק מזהים.</summary>
    private async Task QueueInviteAsync(AppUser user, int currentUserId, CancellationToken ct)
    {
        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var url = $"{storeOptions.Value.PublicBaseUrl.TrimEnd('/')}/account/reset-password" +
                  $"?uid={user.Id}&token={Uri.EscapeDataString(token)}";
        await emailOutbox.EnqueueAsync(user.Email!, EmailTemplateNames.AdminInvite,
            new Dictionary<string, string> { ["name"] = user.FullName, ["url"] = url }, ct);
        logger.LogInformation("Admin invite for user {UserId} queued by {AdminId}", user.Id, currentUserId);
    }

    /// <summary>
    /// בטרנזקציה Serializable, כדי ששני מנהלים שמסירים זה את זה במקביל לא ישאירו את החנות בלי מנהל: הבדיקות והמחיקה רצות
    /// יחד, והשנייה נכשלת ב-Deadlock ורצה שוב על המצב החדש (ושם המחובר כבר לא מנהל, 403). כל ניסיון מתחיל בלי ישויות
    /// טעונות, כדי שניסיון חוזר לא יעבוד על מה שהשתנה בניסיון שנכשל.
    /// </summary>
    public async Task<AdminUserResult> RemoveAsync(int userId, int currentUserId, CancellationToken ct)
    {
        if (userId == currentUserId)
        {
            return new AdminUserResult.Invalid("id", "אי אפשר להסיר את עצמך. מנהל אחר יכול להסיר אותך.");
        }

        var result = await transactions.RunAsync<AdminUserResult>(async _ =>
        {
            transactions.ClearTracking();
            if (await FindAdminAsync(currentUserId) is null)
            {
                return new AdminUserResult.Forbidden();
            }

            var user = await FindAdminAsync(userId);
            if (user is null)
            {
                return new AdminUserResult.NotFound();
            }

            if ((await userManager.GetUsersInRoleAsync(AuthConstants.AdminRole)).Count <= 1)
            {
                return new AdminUserResult.Invalid("id", "זה המנהל האחרון. קודם מוסיפים מנהל אחר.");
            }

            var before = ToDto(user, currentUserId);
            Ensure(await userManager.RemoveFromRoleAsync(user, AuthConstants.AdminRole), "remove admin role");
            if (!await userManager.IsInRoleAsync(user, AuthConstants.CustomerRole))
            {
                Ensure(await userManager.AddToRoleAsync(user, AuthConstants.CustomerRole), "add customer role");
            }

            // לקוח נכנס בלי קוד; וה-SecurityStamp החדש מנתק את העוגיות של הניהול בכל המכשירים.
            user.TwoFactorEnabled = false;
            Ensure(await userManager.UpdateAsync(user), "update user");
            Ensure(await userManager.UpdateSecurityStampAsync(user), "refresh security stamp");
            return new AdminUserResult.Success(before);
        }, IsolationLevel.Serializable, ct);

        if (result is AdminUserResult.Success removed)
        {
            logger.LogInformation("Admin role removed from user {UserId} by {AdminId}", userId, currentUserId);
            await RecordAsync(removed.User, ChangeLogActions.Removed, ct);
        }

        return result;
    }

    /// <summary>
    /// מאפס את מונה הכישלונות ואת הנעילה, ומחדש את ה-SecurityStamp: העוגיות בכל המכשירים מתבטלות בבדיקה הבאה (עד 5
    /// דקות), והכניסה הבאה דורשת סיסמה וקוד. על המנהל המחובר עצמו: גם הוא יתנתק. קישור הזמנה שעוד לא נוצל מתבטל גם הוא
    /// (אפשר לשלוח אותו שוב, ResendInviteAsync).
    /// </summary>
    public async Task<AdminUserResult> UnlockAndSignOutAsync(int userId, int currentUserId, CancellationToken ct)
    {
        if (await FindAdminAsync(currentUserId) is null)
        {
            return new AdminUserResult.Forbidden();
        }

        var user = await FindAdminAsync(userId);
        if (user is null)
        {
            return new AdminUserResult.NotFound();
        }

        Ensure(await userManager.ResetAccessFailedCountAsync(user), "reset failed count");
        Ensure(await userManager.SetLockoutEndDateAsync(user, null), "clear lockout");
        Ensure(await userManager.UpdateSecurityStampAsync(user), "refresh security stamp");
        logger.LogInformation("Admin {UserId} unlocked and signed out by {AdminId}", userId, currentUserId);
        var unlocked = ToDto(user, currentUserId);
        await RecordAsync(unlocked, ChangeLogActions.Unlocked, ct);
        return new AdminUserResult.Success(unlocked);
    }

    /// <summary>משתמש בתפקיד מנהל לפי מזהה, מהמסד, או null.</summary>
    private async Task<AppUser?> FindAdminAsync(int userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is not null && await userManager.IsInRoleAsync(user, AuthConstants.AdminRole) ? user : null;
    }

    /// <summary>המנהל לתצוגה. נעילה שכבר עברה לא מוצגת.</summary>
    private static AdminUserDto ToDto(AppUser user, int currentUserId) => new(
        user.Id,
        user.FullName,
        user.Email ?? "",
        user.PasswordHash is not null,
        user.LockoutEnd is { } end && end > DateTimeOffset.UtcNow ? end.UtcDateTime : null,
        user.Id == currentUserId,
        user.CreatedAt);

    /// <summary>
    /// פעולת Identity שנכשלה עוצרת הכול (וגם מבטלת את הטרנזקציה). מייל או תפקיד כפולים = DuplicateException (הוספה כפולה
    /// במקביל); כל כישלון אחר הוא באג, לא קלט של המנהלת.
    /// </summary>
    private static void Ensure(IdentityResult result, string action)
    {
        if (result.Succeeded)
        {
            return;
        }

        if (result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName" or "UserAlreadyInRole"))
        {
            throw new DuplicateException();
        }

        throw new InvalidOperationException($"Identity failed to {action}: {string.Join(", ", result.Errors.Select(e => e.Code))}");
    }

    /// <summary>המייל או התפקיד כבר נשמרו בבקשה מקבילה.</summary>
    private sealed class DuplicateException : Exception;
}
