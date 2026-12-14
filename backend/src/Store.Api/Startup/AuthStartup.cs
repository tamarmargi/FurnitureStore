using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Store.BL.Services.Account;

namespace Store.Api.Startup;

public static class AuthStartup
{
    public const string AuthCookieName = "store.auth";

    /// <summary>
    /// התחברות עם עוגיית Identity: HttpOnly (JavaScript לא קורא אותה), Secure, ו-SameSite=Strict שחוסם שליחה מאתר אחר
    /// ובכך מונע CSRF. ל-API מחזיר 401/403 במקום הפניה לעמוד התחברות. ה-Policy של הניהול דורש תפקיד Admin וכניסה עם קוד אימות.
    /// </summary>
    public static IServiceCollection AddStoreAuth(this IServiceCollection services, IHostEnvironment environment)
    {
        // Secure בכל סביבה אמיתית (גם Staging). רק בפיתוח ובבדיקות ה-API רץ ב-http, ושם עוגייה Secure לא הייתה נשמרת.
        var securePolicy = environment.IsDevelopment() || environment.IsEnvironment("Testing")
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        services.AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = AuthCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = securePolicy;
            options.ExpireTimeSpan = TimeSpan.FromDays(14);
            options.SlidingExpiration = true;
            options.Events.OnRedirectToLogin = context => WriteStatus(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => WriteStatus(context, StatusCodes.Status403Forbidden);
        });

        // העוגייה הזמנית בין הסיסמה לקוד האימות מקבלת את אותן הגנות.
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = securePolicy;
        });

        // שינוי סיסמה או הסרת מנהל מבטלים עוגיות קיימות תוך 5 דקות לכל היותר.
        // בבדיקה הזו Identity בונה את ההתחברות מחדש ומאבד את amr=mfa, ובלעדיו המנהלת הייתה מאבדת גישה לניהול.
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.FromMinutes(5);
            options.OnRefreshingPrincipal = KeepAuthMethodClaim;
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthConstants.AdminPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => AuthConstants.HasAdminAccess(context.User)));

        return services;
    }

    /// <summary>מעתיק את ה-Claim של אופן הכניסה (amr=mfa) מההתחברות הקודמת לחדשה, כשהעוגייה מתחדשת.</summary>
    private static Task KeepAuthMethodClaim(SecurityStampRefreshingPrincipalContext context)
    {
        var newIdentity = context.NewPrincipal?.Identities.FirstOrDefault();
        var authMethods = context.CurrentPrincipal?.FindAll(AuthConstants.AuthMethodClaim) ?? [];

        if (newIdentity is not null)
        {
            foreach (var claim in authMethods.Where(c => !newIdentity.HasClaim(c.Type, c.Value)))
            {
                newIdentity.AddClaim(new Claim(claim.Type, claim.Value));
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>מחזיר קוד סטטוס בלי הפניה, כדי שה-ProblemDetails של UseStatusCodePages ייכתב.</summary>
    private static Task WriteStatus(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
