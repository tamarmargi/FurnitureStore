using Store.BL.Dtos.Catalog;

namespace Store.BL.Results;

/// <summary>תוצאת עמוד מוצר לפי Slug (R3).</summary>
public abstract record ProductPageResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private ProductPageResult() { }

    /// <summary>המוצר מוצג באתר.</summary>
    public sealed record Found(ProductDetailsDto Product) : ProductPageResult;

    /// <summary>הכתובת השתנתה (Slug ישן, או אותיות גדולות/קטנות שונות): הפניית 301 ל-Slug הנוכחי.</summary>
    public sealed record Moved(string Slug) : ProductPageResult;

    /// <summary>המוצר לא קיים או לא מוצג. SimilarProducts = מוצרים מאותה קטגוריה, או ריק כשהקטגוריה לא ידועה.</summary>
    public sealed record NotFound(IReadOnlyList<ProductCardDto> SimilarProducts) : ProductPageResult;
}
