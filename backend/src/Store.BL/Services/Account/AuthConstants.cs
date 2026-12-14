using System.Security.Claims;
using Store.DAL.Entities;

namespace Store.BL.Services.Account;

/// <summary>שמות קבועים של הרשאות, במקום אחד לכל השכבות.</summary>
public static class AuthConstants
{
    public const string CustomerRole = AppRole.Customer;
    public const string AdminRole = AppRole.Admin;

    /// <summary>שם ה-Policy לכל Endpoint בממשק הניהול.</summary>
    public const string AdminPolicy = "Admin";

    /// <summary>Identity מוסיף את ה-Claim הזה (amr=mfa) רק אחרי כניסה עם קוד אימות.</summary>
    public const string AuthMethodClaim = "amr";
    public const string MultiFactorValue = "mfa";

    /// <summary>
    /// מנהלת עם גישה לממשק הניהול: תפקיד Admin וגם כניסה שעברה קוד אימות. כך 2FA נאכף גם אם מישהו כיבה אותו בחשבון.
    /// </summary>
    public static bool HasAdminAccess(ClaimsPrincipal principal) =>
        principal.IsInRole(AdminRole) && principal.HasClaim(AuthMethodClaim, MultiFactorValue);
}
