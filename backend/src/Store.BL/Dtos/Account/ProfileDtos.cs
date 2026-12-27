namespace Store.BL.Dtos.Account;

/// <summary>
/// האזור האישי (F19, F21, D44): השם, המייל, הטלפון, והכתובת השמורה שממולאת בקופה (null כשעוד אין). בקשה להחלפת
/// מייל לא משנה את Email: הוא מתחלף רק אחרי הלחיצה על הקישור שנשלח לכתובת החדשה.
/// </summary>
public sealed record AccountProfileDto(string FullName, string Email, string? Phone, SavedAddressDto? Address);

/// <summary>כתובת המשלוח השמורה, באותם שדות של טופס הקופה.</summary>
public sealed record SavedAddressDto(string City, string Street, string? Floor, bool HasElevator, string? Notes);

/// <summary>עדכון הפרטים: שם וטלפון (ריק = בלי טלפון).</summary>
public sealed record UpdateProfileRequest(string? FullName, string? Phone);

/// <summary>שמירת הכתובת: עיר ורחוב חובה, קומה, מעלית והערות למוביל רשות.</summary>
public sealed record SaveAddressRequest(string? City, string? Street, string? Floor, bool HasElevator, string? Notes);

/// <summary>בקשה להחלפת המייל: נשלח קישור אישור לכתובת החדשה.</summary>
public sealed record RequestEmailChangeRequest(string? NewEmail);

/// <summary>אישור החלפת המייל לפי הקישור: המשתמש, הכתובת החדשה והטוקן.</summary>
public sealed record ConfirmEmailChangeRequest(int UserId, string? NewEmail, string? Token);

/// <summary>מחיקת החשבון (D81): הסיסמה הנוכחית, כאישור שזו הלקוחה עצמה.</summary>
public sealed record DeleteAccountRequest(string? Password);
