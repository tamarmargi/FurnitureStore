using Store.BL.Dtos.Account;

namespace Store.BL.Results;

/// <summary>תוצאת הרשמה. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record RegisterResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private RegisterResult() { }

    /// <summary>נרשם והתחבר.</summary>
    public sealed record Success(CurrentUserDto User) : RegisterResult;

    /// <summary>כבר קיים חשבון עם המייל הזה.</summary>
    public sealed record EmailTaken : RegisterResult;
}

/// <summary>תוצאת התחברות עם מייל וסיסמה.</summary>
public abstract record LoginResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private LoginResult() { }

    /// <summary>התחבר.</summary>
    public sealed record Success(CurrentUserDto User) : LoginResult;

    /// <summary>הסיסמה נכונה, ונשלח קוד אימות במייל (מנהלת).</summary>
    public sealed record RequiresTwoFactor : LoginResult;

    /// <summary>מייל או סיסמה שגויים.</summary>
    public sealed record InvalidCredentials : LoginResult;

    /// <summary>החשבון ננעל זמנית אחרי ניסיונות כושלים.</summary>
    public sealed record LockedOut : LoginResult;
}

/// <summary>תוצאת השלב השני של ההתחברות (קוד מהמייל).</summary>
public abstract record TwoFactorResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private TwoFactorResult() { }

    /// <summary>הקוד נכון, והמשתמש מחובר.</summary>
    public sealed record Success(CurrentUserDto User) : TwoFactorResult;

    /// <summary>הקוד שגוי או שפג תוקפו, או שאין התחברות שממתינה לקוד.</summary>
    public sealed record InvalidCode : TwoFactorResult;

    /// <summary>החשבון ננעל זמנית אחרי ניסיונות כושלים.</summary>
    public sealed record LockedOut : TwoFactorResult;
}

/// <summary>תוצאת איפוס סיסמה.</summary>
public abstract record ResetPasswordResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private ResetPasswordResult() { }

    /// <summary>הסיסמה הוחלפה.</summary>
    public sealed record Success : ResetPasswordResult;

    /// <summary>הקישור לא תקין, כבר נוצל או שפג תוקפו.</summary>
    public sealed record InvalidToken : ResetPasswordResult;
}
