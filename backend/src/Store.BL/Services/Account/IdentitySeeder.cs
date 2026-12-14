using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Store.DAL.Entities;

namespace Store.BL.Services.Account;

/// <summary>
/// יוצר בעלייה את התפקידים, ואת המנהלת הראשונה אם עוד אין אף מנהל. המנהלת נוצרת בלי סיסמה, עם 2FA פעיל,
/// והסיסמה נקבעת דרך "שכחתי סיסמה". כך אף סיסמה לא נשמרת בקוד או בהגדרות.
/// </summary>
public sealed class IdentitySeeder(
    UserManager<AppUser> userManager,
    RoleManager<AppRole> roleManager,
    IOptions<StoreOptions> storeOptions,
    ILogger<IdentitySeeder> logger)
{
    /// <summary>מריץ את היצירה. בטוח להרצה חוזרת: לא משנה דבר כשהתפקידים והמנהלת כבר קיימים.</summary>
    public async Task SeedAsync()
    {
        foreach (var role in new[] { AuthConstants.CustomerRole, AuthConstants.AdminRole })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roleManager.CreateAsync(new AppRole { Name = role }), $"create role {role}");
            }
        }

        var email = storeOptions.Value.InitialAdminEmail.Trim();
        if (email.Length == 0 || (await userManager.GetUsersInRoleAsync(AuthConstants.AdminRole)).Count > 0)
        {
            return;
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser
            {
                UserName = email,
                Email = email,
                FullName = "מנהלת החנות",
                EmailConfirmed = true,
                TwoFactorEnabled = true,
            };
            EnsureSucceeded(await userManager.CreateAsync(user), "create initial admin");
        }
        else
        {
            // החשבון כבר קיים כלקוח: מאשרים את המייל ומפעילים 2FA, כי הקוד נשלח אליו.
            user.EmailConfirmed = true;
            user.TwoFactorEnabled = true;
            EnsureSucceeded(await userManager.UpdateAsync(user), "update initial admin");
        }

        EnsureSucceeded(await userManager.AddToRoleAsync(user, AuthConstants.AdminRole), "add admin role");
        logger.LogInformation("Initial admin account {UserId} is ready; set its password with 'forgot password'", user.Id);
    }

    /// <summary>עוצר את העלייה אם היצירה נכשלה, כי בלי תפקידים ומנהלת המערכת לא שמישה.</summary>
    private static void EnsureSucceeded(IdentityResult result, string action)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                $"Identity seeding failed to {action}: {string.Join(", ", result.Errors.Select(e => e.Code))}");
        }
    }
}
