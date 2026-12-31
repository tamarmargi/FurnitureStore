using Microsoft.Data.SqlClient;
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
    public Task<Page<ProductCardRow>> QueryCardsAsync(ProductFilter filter, CancellationToken ct) =>
        ToCardRows(Sort(Filter(filter), filter)).ToPageAsync(filter.Skip, filter.Take, ct);

    /// <summary>טקסט החיפוש של המוצרים המוצגים (מפורסמים ובקטגוריה מוצגת), לפי אותו כלל כמו ברשימה.</summary>
    public async Task<IReadOnlyList<string>> ListPublicSearchTextsAsync(IReadOnlyCollection<int> visibleCategoryIds,
        CancellationToken ct) =>
        await Filter(new ProductFilter { VisibleCategoryIds = visibleCategoryIds }).Select(p => p.SearchText).ToListAsync(ct);

    /// <summary>המוצרים הקשורים שנבחרו למוצר בניהול, לפי הסוג והסדר שנקבע (F12).</summary>
    public async Task<IReadOnlyList<RelatedLinkRow>> GetRelatedLinksAsync(int productId, CancellationToken ct) =>
        await db.RelatedProducts.AsNoTracking()
            .Where(r => r.ProductId == productId)
            .OrderBy(r => r.Type).ThenBy(r => r.SortOrder)
            .Select(r => new RelatedLinkRow(r.RelatedProductId, r.Type))
            .ToListAsync(ct);

    /// <summary>העמוד הראשון בלבד, בלי שאילתת COUNT.</summary>
    public async Task<IReadOnlyList<ProductCardRow>> QueryTopCardsAsync(ProductFilter filter, CancellationToken ct) =>
        await ToCardRows(Sort(Filter(filter), filter)).Take(filter.Take).ToListAsync(ct);

    /// <summary>Projection של מוצרים ממוינים לשורת כרטיס: רק השדות שהכרטיס מציג.</summary>
    private static IQueryable<ProductCardRow> ToCardRows(IOrderedQueryable<Product> query) =>
        query.Select(p => new ProductCardRow(
            p.Id,
            p.Name,
            p.Slug,
            p.SaleType,
            p.Labels,
            p.MinPrice,
            p.MaxPrice,
            p.EffectiveMinPrice,
            p.CompareAtPrice,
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

    /// <summary>הצעות לחיפוש: אותו סינון בדיוק כמו ברשימה (מוצג, בקטגוריה מוצגת, מתאים לטקסט), רק עם מעט שדות.</summary>
    public async Task<IReadOnlyList<SuggestionRow>> SuggestAsync(string search, IReadOnlyCollection<int> visibleCategoryIds,
        int take, CancellationToken ct)
    {
        var filter = new ProductFilter { VisibleCategoryIds = visibleCategoryIds, Search = search, Sort = ProductSort.Relevance };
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
    /// ומותגים בלי מסנן המותג. הקטגוריות הראשיות נספרות בלי מסנן הקטגוריה, כדי שאפשר לעבור בין חדרים.
    /// </summary>
    public async Task<ProductFacets> GetFacetsAsync(ProductFilter filter, IReadOnlyCollection<FacetAttribute> attributes,
        bool countRootCategories, CancellationToken ct)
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

        var rootCategories = countRootCategories ? await CountRootCategoriesAsync(filter, ct) : [];

        return new ProductFacets(options, flags, numbers, brands, price, rootCategories);
    }

    /// <summary>
    /// GROUP BY אחד לפי הקטגוריה הראשית של כל שיוך מוצג (העץ עמוק עד 3 רמות, ולכן השורש הוא הקטגוריה, האב או
    /// הסב), ומספר המוצרים השונים בכל אחת. מוצר בשתי תתי-קטגוריות של אותו חדר נספר פעם אחת.
    /// </summary>
    private async Task<List<CategoryCount>> CountRootCategoriesAsync(ProductFilter filter, CancellationToken ct)
    {
        var productIds = Filter(filter, exceptCategory: true).Select(p => p.Id);
        var visible = filter.VisibleCategoryIds;

        return await db.ProductCategories
            .Where(pc => visible.Contains(pc.CategoryId) && productIds.Contains(pc.ProductId))
            .Select(pc => new
            {
                RootId = pc.Category.ParentId == null ? pc.CategoryId
                    : pc.Category.Parent!.ParentId == null ? pc.Category.ParentId.Value
                    : pc.Category.Parent.ParentId.Value,
                pc.ProductId,
            })
            .GroupBy(x => x.RootId)
            .Select(g => new CategoryCount(g.Key, g.Select(x => x.ProductId).Distinct().Count()))
            .ToListAsync(ct);
    }

    /// <summary>
    /// השוואה מדויקת ל-Slug כפי שנשמר. ה-Slugs נשמרים באותיות קטנות, וה-BL מנרמל את הבקשה לפני החיפוש,
    /// כך שהתוצאה לא תלויה ב-Collation של המסד (כלל ניידות 5).
    /// </summary>
    public async Task<ProductLocatorRow?> FindBySlugAsync(string slug, CancellationToken ct)
    {
        return await db.Products
            .AsNoTracking()
            .Where(p => p.Slug == slug)
            .Select(p => new ProductLocatorRow(p.Id, p.Slug, p.Status, p.PrimaryCategoryId,
                p.Categories.Select(c => c.CategoryId).ToList()))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>שאילתה אחת: מוצרים מפורסמים שיש להם שיוך לקטגוריה מוצגת, רק ה-Slug והתאריך, לפי ה-Id.</summary>
    public async Task<IReadOnlyList<ProductSitemapRow>> ListPublicForSitemapAsync(
        IReadOnlyCollection<int> visibleCategoryIds, CancellationToken ct)
    {
        return await db.Products
            .AsNoTracking()
            .Where(p => p.Status == ProductStatus.Published
                        && p.Categories.Any(pc => visibleCategoryIds.Contains(pc.CategoryId)))
            .OrderBy(p => p.Id)
            .Select(p => new ProductSitemapRow(p.Slug, p.UpdatedAt))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Projection אחד לעמוד המוצר, מפוצל לכמה שאילתות (AsSplitQuery): שאילתה לכל רשימה (תמונות, וריאציות, אפשרויות,
    /// תוספות, מאפיינים), במקום JOIN אחד שהיה מכפיל כל וריאציה בכל תמונה.
    /// מאפייני וריאציה ואפשרויות מחיר מוצגים גם כשהמאפיין הוסתר (IsActive=false), כי הם מגדירים מה הלקוח קונה;
    /// מאפייני מפרט מוסתרים כמו במסננים.
    /// </summary>
    public Task<ProductDetailsRow?> GetDetailsAsync(int id, CancellationToken ct)
    {
        return db.Products
            .AsNoTracking()
            .AsSplitQuery()
            .Where(p => p.Id == id)
            .Select(p => new ProductDetailsRow
            {
                Id = p.Id,
                Sku = p.Sku,
                Slug = p.Slug,
                Name = p.Name,
                ShortLine = p.ShortLine,
                Description = p.Description,
                CareInstructions = p.CareInstructions,
                SaleType = p.SaleType,
                Labels = p.Labels,
                Brand = p.Brand == null ? null : new ProductBrandRow(p.Brand.Id, p.Brand.Name, p.Brand.LogoUrl),
                MinPrice = p.MinPrice,
                MaxPrice = p.MaxPrice,
                MinSalePrice = p.MinSalePrice,
                EffectiveMinPrice = p.EffectiveMinPrice,
                CompareAtPrice = p.CompareAtPrice,
                IsInStock = p.IsInStock,
                WarrantyYears = p.WarrantyYears,
                LeadTimeMinDays = p.LeadTimeMinDays,
                LeadTimeMaxDays = p.LeadTimeMaxDays,
                Width = p.Width,
                Depth = p.Depth,
                Height = p.Height,
                DeliveryFee = p.DeliveryFee,
                VideoUrl = p.VideoUrl,
                SeoTitle = p.SeoTitle,
                SeoDescription = p.SeoDescription,
                Images = p.Images
                    .OrderByDescending(i => i.IsMain)
                    .ThenBy(i => i.SortOrder)
                    .ThenBy(i => i.Id)
                    .Select(i => new ProductImageRow(i.Url, i.Alt, i.IsMain, i.OptionId))
                    .ToList(),
                Variants = p.Variants
                    .OrderBy(v => v.SortOrder)
                    .ThenBy(v => v.Id)
                    .Select(v => new ProductVariantRow(
                        v.Id,
                        v.Sku,
                        v.Price,
                        v.SalePrice,
                        v.Stock,
                        v.IsAvailable,
                        v.LeadTimeMinDays,
                        v.LeadTimeMaxDays,
                        v.AttributeValues
                            .Select(a => new VariantValueRow(
                                a.AttributeId,
                                a.Attribute.Code,
                                a.Attribute.Name,
                                a.OptionId,
                                a.Option.Label,
                                a.Option.HexColor,
                                a.Option.SwatchUrl,
                                a.Option.SortOrder))
                            .ToList()))
                    .ToList(),
                PriceOptions = p.PriceOptions
                    .Select(o => new ProductPriceOptionRow(
                        o.AttributeId,
                        o.Attribute.Code,
                        o.Attribute.Name,
                        o.OptionId,
                        o.Option.Label,
                        o.Option.HexColor,
                        o.Option.SwatchUrl,
                        o.PriceDelta,
                        o.IsAvailable,
                        o.SortOrder))
                    .ToList(),
                Addons = p.Addons
                    .Where(a => a.IsActive)
                    .OrderBy(a => a.SortOrder)
                    .ThenBy(a => a.Id)
                    .Select(a => new ProductAddonRow(a.Id, a.Name, a.PriceDelta))
                    .ToList(),
                InfoValues = p.AttributeValues
                    .Where(v => v.Attribute.IsActive)
                    .Select(v => new ProductInfoValueRow(
                        v.AttributeId,
                        v.Attribute.Code,
                        v.Attribute.Name,
                        v.Attribute.DataType,
                        v.Attribute.Unit,
                        v.Option == null ? null : v.Option.Label,
                        v.Option == null ? null : v.Option.SortOrder,
                        v.NumberValue,
                        v.BoolValue,
                        v.TextValue))
                    .ToList(),
            })
            .FirstOrDefaultAsync(ct);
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
        bool exceptBrand = false, bool exceptCategory = false)
    {
        // הקטגוריה שנבחרה כבר מכילה רק קטגוריות מוצגות, ולכן תנאי EXISTS אחד מספיק.
        var categoryScope = exceptCategory ? filter.VisibleCategoryIds : filter.CategoryIds ?? filter.VisibleCategoryIds;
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

        if (filter.WithLabel is { } label)
        {
            query = query.Where(p => (p.Labels & label) == label);
        }

        if (filter.ExcludeIds.Count > 0)
        {
            var excluded = filter.ExcludeIds;
            query = query.Where(p => !excluded.Contains(p.Id));
        }

        if (filter.OnlyIds is { } only)
        {
            query = query.Where(p => only.Contains(p.Id));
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
    /// בנוסף, מק"ט שמתחיל במה שהוקלד (BR-10 מוצא BR-1042), דרך האינדקס הייחודי של NormalizedSku. האינדקס מסונן (מק"ט ריק
    /// בטיוטה, D39), ולכן התנאי NormalizedSku != "" כתוב במפורש: בלעדיו SQL Server לא משתמש באינדקס בשאילתה עם פרמטר.
    /// המילים מכילות רק אותיות וספרות אחרי הנרמול, ולכן אי אפשר להזריק תחביר של Full-Text.
    /// </summary>
    internal static IQueryable<Product> SearchText(IQueryable<Product> query, string search)
    {
        var words = SearchTextNormalizer.Words(search);
        if (words.Count == 0)
        {
            return query.Where(_ => false);
        }

        var fullTextQuery = string.Join(" AND ", words.Select(w => $"\"{w}*\""));
        var skuPrefix = search.Trim().ToUpperInvariant();
        return query.Where(p => EF.Functions.Contains(p.SearchText, fullTextQuery) || p.NormalizedSku != "" && p.NormalizedSku.StartsWith(skuPrefix));
    }

    /// <summary>
    /// "הכי מתאים" לחיפוש (T-22), גם הוא חלק מקוד החיפוש הטקסטואלי שנמצא רק כאן (כלל ניידות 4): קודם מוצר שהמק"ט שלו
    /// מתחיל במה שהוקלד, אחר כך לפי הדירוג של Full-Text (CONTAINSTABLE, אותן מילים כמו בסינון), ובשוויון כמו "מומלץ".
    /// הדירוג מגיע מתת-שאילתה לכל מוצר בתוצאות; זה זול כי התוצאות כבר מסוננות לפי אותו חיפוש.
    /// </summary>
    private IOrderedQueryable<Product> SortByRelevance(IQueryable<Product> query, string search)
    {
        var words = SearchTextNormalizer.Words(search);
        if (words.Count == 0)
        {
            // אין מילים לדרג (ממילא אין תוצאות): CONTAINSTABLE לא מקבל ביטוי ריק.
            return Sort(query, new ProductFilter { VisibleCategoryIds = [], Sort = ProductSort.Recommended });
        }

        var fullTextQuery = string.Join(" AND ", words.Select(w => $"\"{w}*\""));
        var skuPrefix = search.Trim().ToUpperInvariant();
        // A named parameter: the default name (@p0) clashes with the other parameters when this becomes a subquery.
        var ranks = db.Database.SqlQueryRaw<SearchRankRow>(
            "SELECT [KEY] AS ProductId, [RANK] AS Rank FROM CONTAINSTABLE(Products, SearchText, @searchRankQuery)",
            new SqlParameter("@searchRankQuery", fullTextQuery));

        return query
            .OrderByDescending(p => p.NormalizedSku != "" && p.NormalizedSku.StartsWith(skuPrefix))
            // An aggregate (not TOP 1), so SQL Server can join the ranks once instead of looping per product.
            .ThenByDescending(p => ranks.Where(r => r.ProductId == p.Id).Max(r => (int?)r.Rank) ?? 0)
            .ThenByDescending(p => p.IsInStock)
            .ThenByDescending(p => p.SalesCount)
            .ThenBy(p => p.Id);
    }

    /// <summary>
    /// המיון שנבחר, ותמיד בסוף לפי מזהה, כדי שהדפדוף יהיה יציב ולא ידלג או יכפיל מוצרים בין עמודים.
    /// במיון לפי מחיר, מוצרים בלי מחיר ("מחיר לפי הצעה") תמיד בסוף.
    /// </summary>
    private IOrderedQueryable<Product> Sort(IQueryable<Product> query, ProductFilter filter) => filter.Sort switch
    {
        ProductSort.Relevance when filter.Search is not null => SortByRelevance(query, filter.Search),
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

/// <summary>שורת דירוג מ-CONTAINSTABLE: מזהה מוצר והציון שלו בחיפוש (גבוה = מתאים יותר).</summary>
internal sealed class SearchRankRow
{
    public int ProductId { get; init; }
    public int Rank { get; init; }
}
