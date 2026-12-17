namespace Store.BL.Results;

/// <summary>תוצאת פעולה על משתמשי הניהול. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record AdminUserResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private AdminUserResult() { }

    /// <summary>הפעולה הצליחה. User = המצב החדש (בהסרה: המשתמש לפני ההסרה).</summary>
    public sealed record Success(Dtos.Account.AdminUserDto User) : AdminUserResult;

    /// <summary>אין מנהל כזה.</summary>
    public sealed record NotFound : AdminUserResult;

    /// <summary>
    /// המנהל המחובר כבר לא מנהל במסד (הוסר לפני רגע, והעוגייה שלו עוד לא נבדקה מחדש): לא משנים משתמשי ניהול בשמו.
    /// </summary>
    public sealed record Forbidden : AdminUserResult;

    /// <summary>הפעולה לא אפשרית: המייל כבר של מנהל, הסרה עצמית, או הסרת המנהל האחרון.</summary>
    public sealed record Invalid(string Field, string Message) : AdminUserResult;
}
