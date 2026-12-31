using Store.BL.Dtos.Catalog;

namespace Store.BL.Caching;

/// <summary>
/// Cache לנתוני הקטלוג שנקראים בכל עמוד: עץ הקטגוריות עם "החל מ". מאחורי ממשק, כדי שאפשר יהיה לעבור ל-Redis
/// כשיהיו כמה שרתים, בלי לשנות את השירותים.
/// </summary>
public interface ICatalogCache
{
    /// <summary>מחזיר את העץ מה-Cache, או טוען אותו עם load ושומר.</summary>
    Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(
        Func<CancellationToken, Task<IReadOnlyList<CategoryTreeDto>>> load, CancellationToken ct);

    /// <summary>"מבצעי השבוע" בדף הבית מה-Cache, או טוען אותם עם load ושומר (D54).</summary>
    Task<IReadOnlyList<ProductCardDto>> GetWeeklyDealsAsync(
        Func<CancellationToken, Task<IReadOnlyList<ProductCardDto>>> load, CancellationToken ct);

    /// <summary>הכתובות למפת האתר (T-50) מה-Cache, או טוען אותן עם load ושומר.</summary>
    Task<IReadOnlyList<SitemapEntryDto>> GetSitemapAsync(
        Func<CancellationToken, Task<IReadOnlyList<SitemapEntryDto>>> load, CancellationToken ct);

    /// <summary>
    /// מילון החיפוש לתיקון שגיאות כתיב (F02): המילים משמות המוצרים והקטגוריות המוצגים. ברירת המחדל טוענת בכל פעם (בלי
    /// Cache), כדי שמימושים פשוטים, למשל בבדיקות, לא יצטרכו לממש אותו.
    /// </summary>
    Task<IReadOnlyCollection<string>> GetSearchVocabularyAsync(
        Func<CancellationToken, Task<IReadOnlyCollection<string>>> load, CancellationToken ct) => load(ct);

    /// <summary>
    /// מבטל את כל נתוני הקטלוג שב-Cache. קוראים לו <b>רק אחרי</b> שהשמירה במסד הסתיימה (אחרי SaveChanges או Commit),
    /// אחרת בקשה מקבילה עלולה לטעון את הנתונים הישנים ולשמור אותם לשעה.
    /// נקרא אחרי: שמירת קטגוריה או הסתרתה, שינוי מחיר או מחיר מבצע, שינוי בווריאציות, שינוי סטטוס של מוצר,
    /// ושינוי שיוך של מוצר לקטגוריה (T-42, T-43).
    /// </summary>
    void Invalidate();
}
