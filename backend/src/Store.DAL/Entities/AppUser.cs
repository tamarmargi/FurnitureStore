using Microsoft.AspNetCore.Identity;

namespace Store.DAL.Entities;

/// <summary>
/// משתמש באתר (ASP.NET Core Identity): לקוח או מנהל לפי התפקיד. המייל, הטלפון, NormalizedEmail ו-2FA מגיעים מ-IdentityUser.
/// </summary>
public class AppUser : IdentityUser<int>
{
    public string FullName { get; set; } = "";
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// הכתובת שהלקוח ביקש לעבור אליה ועוד לא אישר (D44). רק הקישור לכתובת הזו מתקבל; בקשה חדשה מחליפה אותה ומבטלת
    /// קישורים קודמים.
    /// </summary>
    public string? PendingEmail { get; set; }
    public UserAddress? Address { get; set; }
}

/// <summary>תפקיד במערכת. יש שניים: Customer ו-Admin (F35).</summary>
public class AppRole : IdentityRole<int>
{
    public const string Customer = "Customer";
    public const string Admin = "Admin";
}
