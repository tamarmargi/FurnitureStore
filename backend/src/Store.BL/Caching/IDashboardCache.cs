using Store.BL.Dtos.Admin;

namespace Store.BL.Caching;

/// <summary>
/// Cache ללוח הבקרה בניהול: Aggregations יקרים על כל ההזמנות, נשמרים ל-60 שניות (טבלת ה-Cache בתוכנית העבודה).
/// מאחורי ממשק, כמו ICatalogCache, כדי שאפשר יהיה לעבור ל-Redis.
/// </summary>
public interface IDashboardCache
{
    /// <summary>מחזיר את המדדים מה-Cache, או מחשב אותם עם load ושומר.</summary>
    Task<DashboardStatsDto> GetAsync(Func<CancellationToken, Task<DashboardStatsDto>> load, CancellationToken ct);

    /// <summary>
    /// מבטל את המדדים שב-Cache. קוראים לו <b>רק אחרי</b> שהשמירה במסד הסתיימה. נקרא אחרי: תשלום או עסקה לטיפול
    /// (callback), שינוי סטטוס, הערות או החזר בהזמנה, ובהמשך גם אחרי פנייה חדשה ועריכת מוצר (T-24, T-42).
    /// </summary>
    void Invalidate();
}
