namespace Store.BL.Dtos.Account;

/// <summary>
/// הרשמה של לקוח חדש (F19). הטלפון אופציונלי. TurnstileToken = הטוקן מהווידג'ט של Cloudflare, חובה בהרשמה (F39, D43).
/// </summary>
public sealed record RegisterRequest(string FullName, string Email, string Password, string? Phone, string? TurnstileToken = null);

/// <summary>
/// התחברות עם מייל וסיסמה. RememberMe = עוגייה ל-14 יום במקום עד סגירת הדפדפן. TurnstileToken נדרש אחרי 3 ניסיונות
/// שגויים לאותו חשבון (D43); התשובה 401 מסמנת requiresBotCheck כשהגיע הזמן להציג את הווידג'ט.
/// </summary>
public sealed record LoginRequest(string Email, string Password, bool RememberMe, string? TurnstileToken = null);

/// <summary>קוד האימות שנשלח במייל למנהלת, בשלב השני של ההתחברות.</summary>
public sealed record TwoFactorRequest(string Code, bool RememberMe);

/// <summary>בקשה לקישור איפוס סיסמה.</summary>
public sealed record ForgotPasswordRequest(string Email);

/// <summary>סיסמה חדשה עם הטוקן מהקישור שנשלח במייל.</summary>
public sealed record ResetPasswordRequest(int UserId, string Token, string NewPassword);

/// <summary>המשתמש המחובר, כפי שהאתר וממשק הניהול רואים אותו.</summary>
public sealed record CurrentUserDto(int Id, string FullName, string Email, string? Phone, bool IsAdmin);

/// <summary>
/// תשובת ההתחברות: או משתמש מחובר, או סימון שצריך קוד אימות (מנהלת). ב-RequiresTwoFactor הקוד כבר נשלח במייל.
/// </summary>
public sealed record LoginResponse(bool RequiresTwoFactor, CurrentUserDto? User);
