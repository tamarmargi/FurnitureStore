namespace Store.DAL.Repositories;

/// <summary>מוצר במפת האתר: הכתובת ותאריך העדכון האחרון (UTC).</summary>
public sealed record ProductSitemapRow(string Slug, DateTime UpdatedAt);

/// <summary>שליפות מוצרים לאתר.</summary>
public interface IProductRepository
{
    /// <summary>עמוד אחד של כרטיסי מוצר לפי הסינון והמיון, וספירה כוללת. הכול רץ במסד.</summary>
    Task<Page<ProductCardRow>> QueryCardsAsync(ProductFilter filter, CancellationToken ct);

    /// <summary>עד take מוצרים מוצגים שמתאימים לחיפוש, לפי סדר "מומלץ", להשלמה האוטומטית (R2).</summary>
    Task<IReadOnlyList<SuggestionRow>> SuggestAsync(string search, IReadOnlyCollection<int> visibleCategoryIds, int take,
        CancellationToken ct);

    /// <summary>
    /// ספירות הסינון (Facets) וטווח המחיר עבור אותו סינון, למאפיינים שהתבקשו. countRootCategories = גם ספירה לכל
    /// קטגוריה ראשית (עמוד המבצעים, T-15).
    /// </summary>
    Task<ProductFacets> GetFacetsAsync(ProductFilter filter, IReadOnlyCollection<FacetAttribute> attributes,
        bool countRootCategories, CancellationToken ct);

    /// <summary>עד take כרטיסי מוצר לפי הסינון והמיון, בלי ספירה כוללת (למוצרים דומים).</summary>
    Task<IReadOnlyList<ProductCardRow>> QueryTopCardsAsync(ProductFilter filter, CancellationToken ct);

    /// <summary>המוצר עם ה-Slug הזה, בכל סטטוס, עם הסטטוס והקטגוריות שלו. null אם אין מוצר כזה.</summary>
    Task<ProductLocatorRow?> FindBySlugAsync(string slug, CancellationToken ct);

    /// <summary>
    /// טקסט החיפוש (שם, מק"ט ושורת תיאור, מנורמל) של המוצרים המוצגים באתר, למילון של תיקון שגיאות הכתיב (F02): אותו
    /// טקסט שהחיפוש בודק, כך שמילה מתוקנת באמת נמצאת.
    /// </summary>
    Task<IReadOnlyList<string>> ListPublicSearchTextsAsync(IReadOnlyCollection<int> visibleCategoryIds, CancellationToken ct);

    /// <summary>המוצרים הקשורים שנבחרו למוצר בניהול (F12): המזהה והסוג, לפי הסוג והסדר.</summary>
    Task<IReadOnlyList<RelatedLinkRow>> GetRelatedLinksAsync(int productId, CancellationToken ct);

    /// <summary>כל הנתונים של עמוד המוצר (R3). null אם המוצר נמחק בינתיים.</summary>
    Task<ProductDetailsRow?> GetDetailsAsync(int id, CancellationToken ct);

    /// <summary>ה-Slug ותאריך העדכון של כל מוצר מוצג באתר (מפורסם ובקטגוריה מוצגת), למפת האתר (T-50).</summary>
    Task<IReadOnlyList<ProductSitemapRow>> ListPublicForSitemapAsync(IReadOnlyCollection<int> visibleCategoryIds,
        CancellationToken ct);
}
