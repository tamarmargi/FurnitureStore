namespace Store.BL.Results;

/// <summary>תוצאת פעולה על ספריית המאפיינים. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record AttributeResult<T>
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private AttributeResult() { }

    /// <summary>הפעולה הצליחה. Value = המצב החדש.</summary>
    public sealed record Success(T Value) : AttributeResult<T>;

    /// <summary>אין מאפיין (או קטגוריה) כזה.</summary>
    public sealed record NotFound : AttributeResult<T>;

    /// <summary>השתנה מאז שנטען. Current = המצב העדכני.</summary>
    public sealed record Conflict(T Current) : AttributeResult<T>;

    /// <summary>
    /// הפעולה לא אפשרית: מאפיין או ערך בשימוש, שינוי סוג נעול, קוד תפוס, או שיוך שלא מתאים לסוג. Field = השדה לתיקון.
    /// </summary>
    public sealed record Invalid(string Field, string Message) : AttributeResult<T>;
}
