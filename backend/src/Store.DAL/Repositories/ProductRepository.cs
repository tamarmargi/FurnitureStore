using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>
/// מימוש שליפות המוצרים. השאילתה נבנית כ-IQueryable עד הסוף: סינון, מיון, Projection לשורת כרטיס, ורק אז Skip/Take,
/// כך שאף פעם לא נטענים כל המוצרים לזיכרון (R1). הסינון לפי מאפיינים הוא EXISTS לכל מאפיין, שמשתמש באינדקסים
/// (AttributeId, OptionId, ProductId) ו-(AttributeId, OptionId, VariantId).
/// </summary>
public sealed class ProductRepository(AppDbContext db) : IProductRepository
{
    private const int MaxSwatches = 6;

    /// <summary>מריץ ספירה ועמוד אחד על אותה שאילתה מסוננת וממוינת.</summary>
    public Task<Page<ProductCardRow>> QueryCardsAsync(ProductFilter filter, CancellationToken ct)
    {
        var query = Sort(Filter(filter), filter)
            .Select(p => new ProductCardRow(
                p.Id,
                p.Name,
                p.Slug,
                p.SaleType,
                p.Labels,
                p.MinPrice,
                p.MaxPrice,
                p.EffectiveMinPrice,
                p.MinSalePrice,
                p.IsInStock,
                p.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                // דוגמאות הצבע בסדר הקבוע של ערכי המאפיין, כדי שהכרטיס ייראה אותו דבר בכל טעינה.
                p.Variants.AsQueryable()
                    .Where(ProductVariant.Purchasable)
                    .SelectMany(v => v.AttributeValues)
                    .Where(a => a.Option.HexColor != null || a.Option.SwatchUrl != null)
                    .Select(a => new { a.OptionId, a.Option.Label, a.Option.HexColor, a.Option.SwatchUrl, a.Option.SortOrder })
                    .Distinct()
                    .OrderBy(s => s.SortOrder)
                    .ThenBy(s => s.OptionId)
                    .Take(MaxSwatches)
                    .Select(s => new SwatchRow(s.OptionId, s.Label, s.HexColor, s.SwatchUrl))
                    .ToList()));

        return query.ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>
    /// כל תנאי הסינון: מוצר מוצג באתר, בקטגוריה מוצגת, ולפי הבחירות של הלקוח.
    /// מאפיין וריאציה (צבע, מידה) מתאים רק אם יש וריאציה שאפשר לקנות עם הערך הזה (D23).
    /// </summary>
    private IQueryable<Product> Filter(ProductFilter filter)
    {
        // הקטגוריה שנבחרה כבר מכילה רק קטגוריות מוצגות, ולכן תנאי EXISTS אחד מספיק.
        var categoryScope = filter.CategoryIds ?? filter.VisibleCategoryIds;
        var query = db.Products
            .AsNoTracking()
            .Where(p => p.Status == ProductStatus.Published && p.Categories.Any(pc => categoryScope.Contains(pc.CategoryId)));

        if (filter.PriceMin is { } min)
        {
            query = query.Where(p => p.EffectiveMinPrice >= min);
        }

        if (filter.PriceMax is { } max)
        {
            query = query.Where(p => p.EffectiveMinPrice <= max);
        }

        if (filter.BrandIds.Count > 0)
        {
            var brands = filter.BrandIds;
            query = query.Where(p => p.BrandId != null && brands.Contains(p.BrandId.Value));
        }

        if (filter.InStockOnly)
        {
            query = query.Where(p => p.IsInStock);
        }

        if (filter.OnSaleOnly)
        {
            query = query.Where(p => p.MinSalePrice != null);
        }

        foreach (var option in filter.Options)
        {
            var attributeId = option.AttributeId;
            var optionIds = option.OptionIds;
            query = query.Where(p =>
                p.AttributeValues.Any(v => v.AttributeId == attributeId && v.OptionId != null && optionIds.Contains(v.OptionId.Value))
                || p.Variants.AsQueryable().Where(ProductVariant.Purchasable)
                    .Any(v => v.AttributeValues.Any(a => a.AttributeId == attributeId && optionIds.Contains(a.OptionId)))
                || p.PriceOptions.Any(o => o.IsAvailable && o.AttributeId == attributeId && optionIds.Contains(o.OptionId)));
        }

        foreach (var flag in filter.Flags)
        {
            var attributeId = flag.AttributeId;
            var value = flag.Value;
            query = query.Where(p => p.AttributeValues.Any(v => v.AttributeId == attributeId && v.BoolValue == value));
        }

        foreach (var range in filter.Ranges)
        {
            var attributeId = range.AttributeId;
            var rangeMin = range.Min;
            var rangeMax = range.Max;
            query = query.Where(p => p.AttributeValues.Any(v => v.AttributeId == attributeId
                                                               && (rangeMin == null || v.NumberValue >= rangeMin)
                                                               && (rangeMax == null || v.NumberValue <= rangeMax)));
        }

        return query;
    }

    /// <summary>
    /// המיון שנבחר, ותמיד בסוף לפי מזהה, כדי שהדפדוף יהיה יציב ולא ידלג או יכפיל מוצרים בין עמודים.
    /// במיון לפי מחיר, מוצרים בלי מחיר ("מחיר לפי הצעה") תמיד בסוף.
    /// </summary>
    private static IOrderedQueryable<Product> Sort(IQueryable<Product> query, ProductFilter filter) => filter.Sort switch
    {
        ProductSort.BestSelling => filter.Descending == false
            ? query.OrderBy(p => p.SalesCount).ThenBy(p => p.Id)
            : query.OrderByDescending(p => p.SalesCount).ThenBy(p => p.Id),
        ProductSort.Price => filter.Descending == true
            ? query.OrderBy(p => p.EffectiveMinPrice == null).ThenByDescending(p => p.EffectiveMinPrice).ThenBy(p => p.Id)
            : query.OrderBy(p => p.EffectiveMinPrice == null).ThenBy(p => p.EffectiveMinPrice).ThenBy(p => p.Id),
        ProductSort.Newest => filter.Descending == false
            ? query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id)
            : query.OrderByDescending(p => p.CreatedAt).ThenBy(p => p.Id),
        _ => query
            .OrderByDescending(p => p.IsInStock)
            .ThenByDescending(p => p.SalesCount)
            .ThenByDescending(p => p.CreatedAt)
            .ThenBy(p => p.Id),
    };
}
