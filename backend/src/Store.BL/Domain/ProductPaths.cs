namespace Store.BL.Domain;

/// <summary>
/// הכתובת של עמוד מוצר באתר, כפי שנשמרת בטבלת ההפניות (UrlRedirects). עריכת מוצר (T-42) יוצרת הפניה מהכתובת הישנה
/// לחדשה באותו פורמט, ועמוד המוצר מחפש לפיו Slug ישן. Slugs וכתובות נשמרים תמיד באותיות קטנות (T-42 אוכף),
/// כדי שהחיפוש לא יהיה תלוי ב-Collation של המסד.
/// </summary>
public static class ProductPaths
{
    public const string Prefix = "/product/";

    /// <summary>האורך המרבי של Slug, כמו בעמודה במסד.</summary>
    public const int MaxSlugLength = 200;

    /// <summary>הכתובת של המוצר לפי ה-Slug שלו.</summary>
    public static string Of(string slug) => Prefix + slug;

    /// <summary>ה-Slug מתוך כתובת של עמוד מוצר. false לכתובת של עמוד אחר (למשל קטגוריה).</summary>
    public static bool TryGetSlug(string path, out string slug)
    {
        slug = path.StartsWith(Prefix, StringComparison.Ordinal) ? path[Prefix.Length..] : "";
        return slug.Length > 0;
    }
}
