namespace Store.BL.Results;

/// <summary>תוצאת שליחת פנייה. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record CreateLeadResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private CreateLeadResult() { }

    /// <summary>הפנייה נשמרה (גם אם סומנה כחשודה בספאם, F39).</summary>
    public sealed record Accepted : CreateLeadResult;

    /// <summary>המוצר לא קיים או לא מוצג באתר.</summary>
    public sealed record ProductNotFound : CreateLeadResult;

    /// <summary>בקשת הצעת מחיר למוצר שנמכר באתר (לא "מחיר לפי הצעה").</summary>
    public sealed record QuoteNotOffered : CreateLeadResult;
}
