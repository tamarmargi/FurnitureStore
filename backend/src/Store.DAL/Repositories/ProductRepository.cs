using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;
using Store.DAL.Search;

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

    /// <summary>הצעות לחיפוש: אותו סינון בדיוק כמו ברשימה (מוצג, בקטגוריה מוצגת, מתאים לטקסט), רק עם מעט שדות.</summary>
    public async Task<IReadOnlyList<SuggestionRow>> SuggestAsync(string search, IReadOnlyCollection<int> visibleCategoryIds,
        int take, CancellationToken ct)
    {
        var filter = new ProductFilter { VisibleCategoryIds = visibleCategoryIds, Search = search };
        return await Sort(Filter(filter), filter)
            .Take(take)
            .Select(p => new SuggestionRow(
                p.Id,
                p.Name,
                p.Slug,
                p.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                p.SaleType,
                p.EffectiveMinPrice))
            .ToListAsync(ct);
    }

    /// <summary>
    /// ספירות ה-Facets וטווח המחיר לפי הסינון הנוכחי. מאפיין שהלקוח כבר בחר בו נספר בלי הבחירה שלו עצמו,
    /// כך שאפשר להוסיף ערך נוסף ("או"). שאר המאפיינים נספרים יחד בשאילתה אחת לכל סוג. טווח המחיר בלי מסנן המחיר,
    /// ומותגים בלי מסנן המותג.
    /// </summary>
    public async Task<ProductFacets> GetFacetsAsync(ProductFilter filter, IReadOnlyCollection<FacetAttribute> attributes,
        CancellationToken ct)
    {
        var selected = filter.Options.Select(o => o.AttributeId)
            .Concat(filter.Flags.Select(f => f.AttributeId))
            .Concat(filter.Ranges.Select(r => r.AttributeId))
            .ToHashSet();

        var options = new List<OptionCount>();
        var flags = new List<FlagCount>();
        var numbers = new List<NumberSpan>();

        // כל המאפיינים שלא נבחרו: שאילתה אחת לכל סוג, על כל המוצרים שמתאימים לסינון המלא.
        var unselected = attributes.Where(a => !selected.Contains(a.Id)).ToList();
        await CountAsync(Filter(filter), unselected, options, flags, numbers, ct);

        // מאפיין שנבחר: נספר על המוצרים שמתאימים לכל השאר, בלי התנאי שלו עצמו.
        foreach (var attribute in attributes.Where(a => selected.Contains(a.Id)))
        {
            await CountAsync(Filter(filter, exceptAttributeId: attribute.Id), [attribute], options, flags, numbers, ct);
        }

        var brands = await Filter(filter, exceptBrand: true)
            .Where(p => p.BrandId != null)
            .GroupBy(p => new { BrandId = p.BrandId!.Value, p.Brand!.Name })
            .Select(g => new BrandCount(g.Key.BrandId, g.Key.Name, g.Count()))
            .ToListAsync(ct);

        var price = await Filter(filter, exceptPrice: true)
            .Where(p => p.EffectiveMinPrice != null)
            .GroupBy(_ => 1)
            .Select(g => new PriceSpan(g.Min(p => p.EffectiveMinPrice!.Value), g.Max(p => p.EffectiveMinPrice!.Value)))
            .FirstOrDefaultAsync(ct);

        return new ProductFacets(options, flags, numbers, brands, price);
    }

    /// <summary>מריץ את ספירות המאפיינים לפי הסוג שלהם, על קבוצת המוצרים שקיבל, ומוסיף לתוצאות.</summary>
    private async Task CountAsync(IQueryable<Product> products, IReadOnlyCollection<FacetAttribute> attributes,
        List<OptionCount> options, List<FlagCount> flags, List<NumberSpan> numbers, CancellationToken ct)
    {
        var productIds = products.Select(p => p.Id);

        var optionIds = Ids(attributes, AttributeDataType.Option, AttributeDataType.MultiOption);
        if (optionIds.Count > 0)
        {
            options.AddRange(await CountOptionsAsync(productIds, optionIds, ct));
        }

        var flagIds = Ids(attributes, AttributeDataType.Boolean);
        if (flagIds.Count > 0)
        {
            flags.AddRange(await db.ProductAttributeValues
                .Where(v => flagIds.Contains(v.AttributeId) && v.BoolValue == true && productIds.Contains(v.ProductId))
                .GroupBy(v => v.AttributeId)
                .Select(g => new FlagCount(g.Key, g.Select(v => v.ProductId).Distinct().Count()))
                .ToListAsync(ct));
        }

        var numberIds = Ids(attributes, AttributeDataType.Number);
        if (numberIds.Count > 0)
        {
            numbers.AddRange(await db.ProductAttributeValues
                .Where(v => numberIds.Contains(v.AttributeId) && v.NumberValue != null && productIds.Contains(v.ProductId))
                .GroupBy(v => v.AttributeId)
                .Select(g => new NumberSpan(g.Key, g.Min(v => v.NumberValue!.Value), g.Max(v => v.NumberValue!.Value)))
                .ToListAsync(ct));
        }
    }

    /// <summary>
    /// GROUP BY אחד: לכל ערך, כמה מוצרים שונים מתאימים לו, מכל שלושת המקורות: ערך קבוע של המוצר,
    /// וריאציה שאפשר לקנות (D23), או אפשרות מחיר זמינה. אותם מקורות בדיוק כמו בסינון, כדי שהמספר יתאים לתוצאה.
    /// </summary>
    private async Task<List<OptionCount>> CountOptionsAsync(IQueryable<int> productIds, IReadOnlyCollection<int> attributeIds,
        CancellationToken ct)
    {
        var fromValues = db.ProductAttributeValues
            .Where(v => attributeIds.Contains(v.AttributeId) && v.OptionId != null && productIds.Contains(v.ProductId))
            .Select(v => new { v.AttributeId, OptionId = v.OptionId!.Value, v.ProductId });
        var fromVariants = db.ProductVariants
            .Where(ProductVariant.Purchasable)
            .Where(v => productIds.Contains(v.ProductId))
            .SelectMany(v => v.AttributeValues
                .Where(a => attributeIds.Contains(a.AttributeId))
                .Select(a => new { a.AttributeId, a.OptionId, v.ProductId }));
        var fromPriceOptions = db.ProductPriceOptions
            .Where(o => o.IsAvailable && attributeIds.Contains(o.AttributeId) && productIds.Contains(o.ProductId))
            .Select(o => new { o.AttributeId, o.OptionId, o.ProductId });

        return await fromValues.Concat(fromVariants).Concat(fromPriceOptions)
            .GroupBy(x => new { x.AttributeId, x.OptionId })
            .Select(g => new OptionCount(g.Key.AttributeId, g.Key.OptionId, g.Select(x => x.ProductId).Distinct().Count()))
            .ToListAsync(ct);
    }

    /// <summary>מזהי המאפיינים מהסוגים שהתבקשו.</summary>
    private static List<int> Ids(IEnumerable<FacetAttribute> attributes, params AttributeDataType[] types) =>
        attributes.Where(a => types.Contains(a.DataType)).Select(a => a.Id).ToList();

    /// <summary>
    /// כל תנאי הסינון: מוצר מוצג באתר, בקטגוריה מוצגת, ולפי הבחירות של הלקוח.
    /// מאפיין וריאציה (צבע, מידה) מתאים רק אם יש וריאציה שאפשר לקנות עם הערך הזה (D23).
    /// הפרמטרים except* משמשים את ה-Facets: אותו סינון בדיוק, בלי התנאי של מה שסופרים כרגע (T-12).
    /// </summary>
    private IQueryable<Product> Filter(ProductFilter filter, int? exceptAttributeId = null, bool exceptPrice = false,
        bool exceptBrand = false)
    {
        // הקטגוריה שנבחרה כבר מכילה רק קטגוריות מוצגות, ולכן תנאי EXISTS אחד מספיק.
        var categoryScope = filter.CategoryIds ?? filter.VisibleCategoryIds;
        var query = db.Products
            .AsNoTracking()
            .Where(p => p.Status == ProductStatus.Published && p.Categories.Any(pc => categoryScope.Contains(pc.CategoryId)));

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            query = SearchText(query, filter.Search);
        }

        if (!exceptPrice && filter.PriceMin is { } min)
        {
            query = query.Where(p => p.EffectiveMinPrice >= min);
        }

        if (!exceptPrice && filter.PriceMax is { } max)
        {
            query = query.Where(p => p.EffectiveMinPrice <= max);
        }

        if (!exceptBrand && filter.BrandIds.Count > 0)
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

        foreach (var option in filter.Options.Where(o => o.AttributeId != exceptAttributeId))
        {
            var attributeId = option.AttributeId;
            var optionIds = option.OptionIds;
            query = query.Where(p =>
                p.AttributeValues.Any(v => v.AttributeId == attributeId && v.OptionId != null && optionIds.Contains(v.OptionId.Value))
                || p.Variants.AsQueryable().Where(ProductVariant.Purchasable)
                    .Any(v => v.AttributeValues.Any(a => a.AttributeId == attributeId && optionIds.Contains(a.OptionId)))
                || p.PriceOptions.Any(o => o.IsAvailable && o.AttributeId == attributeId && optionIds.Contains(o.OptionId)));
        }

        foreach (var flag in filter.Flags.Where(f => f.AttributeId != exceptAttributeId))
        {
            var attributeId = flag.AttributeId;
            var value = flag.Value;
            query = query.Where(p => p.AttributeValues.Any(v => v.AttributeId == attributeId && v.BoolValue == value));
        }

        foreach (var range in filter.Ranges.Where(r => r.AttributeId != exceptAttributeId))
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
    /// כל קוד החיפוש הטקסטואלי נמצא כאן בלבד (כלל ניידות 4): במעבר ל-PostgreSQL מחליפים רק את הפונקציה הזו.
    /// Full-Text על SearchText, לפי תחילת כל מילה ("מיט" מוצא "מיטה"), וכל המילים חייבות להופיע.
    /// בנוסף, מק"ט שמתחיל במה שהוקלד (BR-10 מוצא BR-1042), דרך האינדקס הייחודי של NormalizedSku.
    /// המילים מכילות רק אותיות וספרות אחרי הנרמול, ולכן אי אפשר להזריק תחביר של Full-Text.
    /// </summary>
    private static IQueryable<Product> SearchText(IQueryable<Product> query, string search)
    {
        var words = SearchTextNormalizer.Words(search);
        if (words.Count == 0)
        {
            return query.Where(_ => false);
        }

        var fullTextQuery = string.Join(" AND ", words.Select(w => $"\"{w}*\""));
        var skuPrefix = search.Trim().ToUpperInvariant();
        return query.Where(p => EF.Functions.Contains(p.SearchText, fullTextQuery) || p.NormalizedSku.StartsWith(skuPrefix));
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
