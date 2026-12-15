namespace Store.BL.Results;

/// <summary>תוצאת שמירה או מחיקה בממשק התוכן. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record ContentSaveResult<T>
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private ContentSaveResult() { }

    /// <summary>נשמר. Value = המצב החדש, עם ה-RowVersion החדש (במחיקה: הערך שנמחק).</summary>
    public sealed record Success(T Value) : ContentSaveResult<T>;

    /// <summary>אין פריט כזה.</summary>
    public sealed record NotFound : ContentSaveResult<T>;

    /// <summary>הפריט השתנה מאז שנטען (RowVersion אחר). Current = המצב העדכני.</summary>
    public sealed record Conflict(T Current) : ContentSaveResult<T>;
}
