namespace Store.BL.Results;

/// <summary>תוצאת פעולה על קטגוריות בניהול. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record CategoryResult<T>
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private CategoryResult() { }

    /// <summary>הפעולה הצליחה. Value = המצב החדש.</summary>
    public sealed record Success(T Value) : CategoryResult<T>;

    /// <summary>אין קטגוריה כזו.</summary>
    public sealed record NotFound : CategoryResult<T>;

    /// <summary>הקטגוריה (או העץ) השתנו מאז שנטענו. Current = המצב העדכני.</summary>
    public sealed record Conflict(T Current) : CategoryResult<T>;

    /// <summary>
    /// הפעולה לא אפשרית במבנה הנוכחי: עומק מעל 3, העברה לתוך עצמה, כתובת תפוסה, או מחיקה בלי קטגוריה להעברה.
    /// Field = השדה שהמנהלת צריכה לתקן; Message = הסבר.
    /// </summary>
    public sealed record Invalid(string Field, string Message) : CategoryResult<T>;
}
