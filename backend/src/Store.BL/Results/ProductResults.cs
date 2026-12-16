namespace Store.BL.Results;

/// <summary>תוצאת עריכת מוצר בניהול (T-42). רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record ProductResult<T>
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private ProductResult() { }

    /// <summary>הפעולה הצליחה. Value = המצב החדש.</summary>
    public sealed record Success(T Value) : ProductResult<T>;

    /// <summary>אין מוצר כזה (או רשומה כזו ביומן).</summary>
    public sealed record NotFound : ProductResult<T>;

    /// <summary>המוצר או אחת הווריאציות שלו השתנו מאז שנטענו. Current = המצב העדכני.</summary>
    public sealed record Conflict(T Current) : ProductResult<T>;

    /// <summary>
    /// הנתונים לא מתאימים למצב הנוכחי: מק"ט או כתובת תפוסים, ערך שלא שייך למאפיין, שדה חובה חסר בפרסום. Field = השדה
    /// לתיקון (למשל Variants[2].Sku); Message = הסבר.
    /// </summary>
    public sealed record Invalid(string Field, string Message) : ProductResult<T>;
}
