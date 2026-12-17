using Store.BL.Dtos.Account;

namespace Store.BL.Results;

/// <summary>תוצאת פעולה באזור האישי. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record ProfileResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private ProfileResult() { }

    /// <summary>הצליח. Profile = המצב החדש (null בפעולות שלא מחזירות פרטים).</summary>
    public sealed record Success(AccountProfileDto? Profile) : ProfileResult;

    /// <summary>החשבון של העוגייה כבר לא קיים.</summary>
    public sealed record NotFound : ProfileResult;

    /// <summary>הכתובת כבר של חשבון אחר.</summary>
    public sealed record EmailTaken : ProfileResult;

    /// <summary>הקישור לאישור החלפת המייל שגוי, ישן, הוחלף בבקשה חדשה, או שפג תוקפו.</summary>
    public sealed record InvalidToken : ProfileResult;

    /// <summary>
    /// חשבון ניהול לא מחליף מייל מהאזור האישי (D44): קוד הכניסה נשלח למייל, ועוגייה גנובה הייתה מספיקה להשתלטות.
    /// </summary>
    public sealed record AdminNotAllowed : ProfileResult;

    /// <summary>יותר מדי בקשות להחלפת מייל בשעה האחרונה.</summary>
    public sealed record TooManyRequests : ProfileResult;
}
