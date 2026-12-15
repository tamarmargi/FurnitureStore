namespace Store.BL.Caching;

/// <summary>זמני ה-Cache מהסעיף "Cache" ב-appsettings. ברירות המחדל לפי טבלת ה-Cache בתוכנית העבודה.</summary>
public sealed class CacheOptions
{
    public const string SectionName = "Cache";

    /// <summary>עץ הקטגוריות ו"החל מ": משתנים לעתים רחוקות, ונקראים בכל עמוד.</summary>
    public TimeSpan Catalog { get; set; } = TimeSpan.FromHours(1);

    /// <summary>לוח הבקרה בניהול: Aggregations יקרים, ומתעדכן גם ב-Invalidate אחרי כל שינוי בהזמנה.</summary>
    public TimeSpan Dashboard { get; set; } = TimeSpan.FromSeconds(60);
}
