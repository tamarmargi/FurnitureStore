namespace Store.BL.Caching;

/// <summary>
/// Cache לתוכן שנקרא בכל עמוד (F28): פרטי החנות, הפס העליון, הבאנרים ועמודי התוכן. שעה, או עד שמירה בממשק התוכן
/// (טבלת ה-Cache בתוכנית העבודה). מאחורי ממשק, כמו ICatalogCache, כדי שאפשר יהיה לעבור ל-Redis.
/// </summary>
public interface IContentCache
{
    /// <summary>מחזיר את הערך מה-Cache לפי המפתח, או טוען אותו עם load ושומר. null לא נשמר (למשל עמוד שלא נמצא).</summary>
    Task<T?> GetAsync<T>(string key, Func<CancellationToken, Task<T?>> load, CancellationToken ct) where T : class;

    /// <summary>מבטל את כל התוכן שב-Cache. קוראים לו <b>רק אחרי</b> שהשמירה במסד הסתיימה.</summary>
    void Invalidate();
}
