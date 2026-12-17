namespace Store.BL.Dtos.Account;

/// <summary>
/// מנהל ברשימת משתמשי הניהול (F35, D42). HasPassword = false: עוד לא קבע סיסמה מהקישור שנשלח לו. LockedOutUntil = הנעילה
/// אחרי ניסיונות כניסה שגויים (UTC), או null. IsCurrentUser = המנהל שמחובר עכשיו (אותו אי אפשר להסיר).
/// </summary>
public sealed record AdminUserDto(
    int Id,
    string FullName,
    string Email,
    bool HasPassword,
    DateTime? LockedOutUntil,
    bool IsCurrentUser,
    DateTime CreatedAt);

/// <summary>הוספת מנהל: שם ומייל. מייל של לקוח קיים מקבל הרשאת ניהול.</summary>
public sealed record AddAdminUserRequest(string? FullName, string? Email);
