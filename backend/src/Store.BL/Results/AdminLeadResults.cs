namespace Store.BL.Results;

/// <summary>תוצאת פעולה על פנייה בניהול. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record AdminLeadResult<T>
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private AdminLeadResult() { }

    /// <summary>הפעולה הצליחה. Value = המצב החדש (במחיקה: המצב לפני המחיקה).</summary>
    public sealed record Success(T Value) : AdminLeadResult<T>;

    /// <summary>אין פנייה כזו.</summary>
    public sealed record NotFound : AdminLeadResult<T>;

    /// <summary>הפנייה השתנתה מאז שנטענה. Current = המצב העדכני.</summary>
    public sealed record Conflict(T Current) : AdminLeadResult<T>;
}
