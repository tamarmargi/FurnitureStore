namespace Store.BL.Results;

/// <summary>תוצאת פעולה על קופון בניהול. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record CouponResult<T>
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private CouponResult() { }

    /// <summary>הפעולה הצליחה. Value = המצב החדש.</summary>
    public sealed record Success(T Value) : CouponResult<T>;

    /// <summary>אין קופון כזה.</summary>
    public sealed record NotFound : CouponResult<T>;

    /// <summary>הקופון השתנה מאז שנטען (או שהשתמשו בו באותו רגע). Current = המצב העדכני.</summary>
    public sealed record Conflict(T Current) : CouponResult<T>;

    /// <summary>הנתונים לא מתאימים: קוד תפוס, קטגוריה שלא קיימת, מכסה קטנה מהשימוש, או מחיקה של קופון שכבר שימש.</summary>
    public sealed record Invalid(string Field, string Message) : CouponResult<T>;
}
