using System.Globalization;
using FluentValidation;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Common;
using Store.BL.Mapping;
using Store.BL.Results;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;
using Store.DAL.Search;
using ValidationException = Store.BL.Exceptions.ValidationException;

namespace Store.BL.Services.Catalog;

/// <summary>שליפות הקטלוג הציבוריות (צד הלקוח).</summary>
public interface ICatalogQueryService
{
    /// <summary>עץ הקטגוריות המוצגות, עם "החל מ" לכל קטגוריה. מגיע מה-Cache.</summary>
    Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(CancellationToken ct);

    /// <summary>
    /// עמוד אחד של מוצרים לפי הסינון והמיון (R1), ובעמוד הראשון גם המסננים עם הספירות וטווח המחיר (T-12).
    /// קלט לא תקין זורק ValidationException.
    /// </summary>
    Task<ProductListDto> GetProductsAsync(ProductQueryParameters parameters, CancellationToken ct);

    /// <summary>השלמה אוטומטית לשורת החיפוש (F02, R2): עד 6 מוצרים עם תמונה ומחיר, וקטגוריות מתאימות.</summary>
    Task<SuggestionsDto> SuggestAsync(SuggestQuery query, CancellationToken ct);

    /// <summary>
    /// עמוד מוצר לפי Slug (R3): המוצר אם הוא מוצג, הפניה ל-Slug הנוכחי אם הכתובת השתנתה, או "לא נמצא" עם מוצרים דומים.
    /// </summary>
    Task<ProductPageResult> GetProductPageAsync(string slug, CancellationToken ct);

    /// <summary>
    /// "מבצעי השבוע" בדף הבית (D54): עד 8 מוצרים — קודם אלה שהמנהלת סימנה, ואחריהם מוצרים במבצע, הנמכרים ביותר קודם.
    /// </summary>
    Task<IReadOnlyList<ProductCardDto>> GetWeeklyDealsAsync(CancellationToken ct);

    /// <summary>
    /// הנתיב הנוכחי של קטגוריה שהכתובת שלה השתנתה או שנמחקה (D36), לפי שרשרת ההפניות, או הנתיב באותיות קטנות
    /// לכתובת שנכתבה באותיות גדולות. null כשהקטגוריה קיימת בדיוק כך, כשאין הפניה, או כשהיעד אינו קטגוריה מוצגת.
    /// </summary>
    Task<string?> FindCategoryRedirectAsync(string path, CancellationToken ct);
}

/// <summary>מימוש השליפות מעל ה-Repositories, עם Cache לנתונים שנקראים בכל עמוד.</summary>
public sealed class CatalogQueryService(
    ICategoryRepository categories,
    IProductRepository products,
    ICatalogLookupRepository lookups,
    ICatalogCache cache,
    IValidator<ProductQueryParameters> productQueryValidator,
    IValidator<SuggestQuery> suggestValidator) : ICatalogQueryService
{
    private const int MaxCategorySuggestions = 3;
    private const int SimilarProductsCount = 8;
    public const int WeeklyDealsCount = 8;
    private const int MaxRedirectHops = 5;
    private const int MaxCategoryPathLength = 400;

    /// <summary>מחזיר את העץ מה-Cache, וטוען אותו מהמסד רק כשאין בו.</summary>
    public Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(CancellationToken ct) =>
        cache.GetCategoryTreeAsync(LoadCategoryTreeAsync, ct);

    /// <summary>
    /// בודק את הפרמטרים, מתרגם קטגוריה ומאפיינים למזהים, ומריץ שאילתה אחת במסד.
    /// הקטגוריות המוצגות לקוחות מהעץ שב-Cache, כך שהכלל "קטגוריה מוצגת רק אם כל האבות שלה מוצגים" נמצא במקום אחד.
    /// </summary>
    public async Task<ProductListDto> GetProductsAsync(ProductQueryParameters parameters, CancellationToken ct)
    {
        await productQueryValidator.EnsureValidAsync(parameters, ct);

        var tree = await GetCategoryTreeAsync(ct);
        var allNodes = Flatten(tree).ToList();

        var selectedBrands = await ResolveBrandsAsync(parameters.Brand, ct);
        var filter = new ProductFilter
        {
            VisibleCategoryIds = allNodes.Select(n => n.Id).ToList(),
            CategoryIds = ResolveCategory(parameters.Category, allNodes),
            Search = string.IsNullOrWhiteSpace(parameters.Q) ? null : parameters.Q.Trim(),
            PriceMin = parameters.PriceMin,
            PriceMax = parameters.PriceMax,
            BrandIds = selectedBrands.Select(b => b.Id).ToList(),
            InStockOnly = parameters.InStock,
            OnSaleOnly = parameters.OnSale,
            Sort = parameters.Sort switch
            {
                "bestSelling" => ProductSort.BestSelling,
                "price" => ProductSort.Price,
                "newest" => ProductSort.Newest,
                "relevance" => ProductSort.Relevance,
                // בחיפוש בלי מיון מפורש: הכי מתאים קודם (T-22).
                null when !string.IsNullOrWhiteSpace(parameters.Q) => ProductSort.Relevance,
                _ => ProductSort.Recommended,
            },
            Descending = parameters.Dir switch { "asc" => false, "desc" => true, _ => null },
            Skip = parameters.Skip,
            Take = parameters.PageSize,
        };
        filter = await ResolveAttributesAsync(parameters.AttrTokens.ToList(), filter, ct);

        var page = await products.QueryCardsAsync(filter, ct);
        string? corrected = null;
        // שגיאת כתיב (F02): רק כשהחיפוש עצמו לא מצא כלום, ולא כשמסנן אחר (מחיר, מותג, מלאי, מבצע, מאפיין) הוא שאיפס
        // את התוצאות; והתיקון נלקח רק אם הוא מוצא מוצרים. אז גם המסננים והעמודים הבאים מחושבים לפי החיפוש המתוקן.
        var onlySearchFilters = parameters is { PriceMin: null, PriceMax: null, InStock: false, OnSale: false }
                                && parameters.Brand.Count == 0 && parameters.Attr.Count == 0;
        if (page.Total == 0 && filter.Search is not null && onlySearchFilters
            && SearchSpelling.Correct(filter.Search, await GetSearchVocabularyAsync(ct)) is { } fixedSearch)
        {
            var fixedFilter = filter with { Search = fixedSearch };
            var fixedPage = await products.QueryCardsAsync(fixedFilter, ct);
            if (fixedPage.Total > 0)
            {
                (filter, page, corrected) = (fixedFilter, fixedPage, fixedSearch);
            }
        }

        var items = page.Items.Select(r => r.ToCardDto()).ToList();
        var paged = new PagedResult<ProductCardDto>(items, parameters.Page, parameters.PageSize, page.Total);

        // המסננים לא משתנים בין עמודים, ולכן מחושבים רק בעמוד הראשון ("טען עוד" לא צריך אותם).
        if (parameters.Page != 1)
        {
            return new ProductListDto(items, paged.Page, paged.PageSize, paged.Total, paged.HasMore, null, null, corrected);
        }

        // עמוד המבצעים (F05) ועמוד תוצאות החיפוש (T-22) מרכזים מוצרים מכל החדרים, ולכן מציגים גם מסנן לפי קטגוריה
        // ראשית, עם ספירה.
        var countRootCategories = parameters.OnSale || filter.Search is not null;
        var filterAttributes = await GetFilterAttributesAsync(parameters.Category, allNodes, ct);
        var facets = await products.GetFacetsAsync(
            filter, filterAttributes.Select(a => new FacetAttribute(a.Id, a.DataType)).ToList(), countRootCategories, ct);

        var facetDtos = FacetMapping.ToFacetDtos(filterAttributes, facets, filter, selectedBrands);
        if (countRootCategories && FacetMapping.ToCategoryFacet(tree, facets.RootCategories, parameters.Category) is { } categoryFacet)
        {
            facetDtos = facetDtos.Prepend(categoryFacet).ToList();
        }

        return new ProductListDto(items, paged.Page, paged.PageSize, paged.Total, paged.HasMore,
            facetDtos, FacetMapping.ToPriceRangeDto(facets.Price), corrected);
    }

    /// <summary>
    /// המאפיינים שמוצגים כמסננים: אלה שמסומנים "מסנן באתר" בקטגוריה שנבחרה או באחת מקטגוריות האב שלה (ירושה, F27).
    /// בלי קטגוריה (למשל עמוד המבצעים) אין מסנני מאפיינים, כי לכל קטגוריה יש מאפיינים אחרים; נשארים מחיר ומותג.
    /// </summary>
    private async Task<IReadOnlyList<FilterAttributeRow>> GetFilterAttributesAsync(string? categoryPath,
        IReadOnlyList<CategoryTreeDto> nodes, CancellationToken ct)
    {
        if (categoryPath is null)
        {
            return [];
        }

        var selfAndAncestors = SelfAndAncestors(categoryPath, nodes).Select(n => n.Id).ToList();
        return await lookups.GetFilterAttributesAsync(selfAndAncestors, ct);
    }

    /// <summary>הקטגוריה וכל האבות שלה, מהשורש אליה: נתיב קצר יותר = קטגוריה גבוהה יותר בעץ.</summary>
    private static List<CategoryTreeDto> SelfAndAncestors(string categoryPath, IEnumerable<CategoryTreeDto> nodes) =>
        nodes
            .Where(n => n.Path == categoryPath || categoryPath.StartsWith(n.Path + "/", StringComparison.Ordinal))
            .OrderBy(n => n.Path.Length)
            .ToList();

    /// <summary>
    /// מוצרים מהמסד (אותו חיפוש כמו ברשימה, כך שהלחיצה על "לכל התוצאות" תראה את אותם מוצרים),
    /// וקטגוריות מהעץ שב-Cache, ששמן מכיל את כל המילים שהוקלדו בתחילת מילה, אחרי אותו נרמול.
    /// </summary>
    public async Task<SuggestionsDto> SuggestAsync(SuggestQuery query, CancellationToken ct)
    {
        await suggestValidator.EnsureValidAsync(query, ct);
        var search = query.Q!.Trim();

        var nodes = Flatten(await GetCategoryTreeAsync(ct)).ToList();
        var (rows, categories) = await SuggestForAsync(search, nodes, ct);
        if (rows.Count > 0 || categories.Count > 0
            || SearchSpelling.Correct(search, await GetSearchVocabularyAsync(ct)) is not { } corrected)
        {
            return new SuggestionsDto(rows.Select(r => r.ToSuggestionDto()).ToList(), categories);
        }

        // שום דבר לא נמצא: אולי שגיאת כתיב (F02). מחפשים שוב במילים המתוקנות, ומחזירים גם את החיפוש המתוקן.
        (rows, categories) = await SuggestForAsync(corrected, nodes, ct);
        return new SuggestionsDto(rows.Select(r => r.ToSuggestionDto()).ToList(), categories,
            rows.Count > 0 || categories.Count > 0 ? corrected : null);
    }

    /// <summary>המוצרים מהמסד והקטגוריות מהעץ, ששמן מכיל את כל המילים בתחילת מילה.</summary>
    private async Task<(IReadOnlyList<SuggestionRow> Rows, List<CategorySuggestionDto> Categories)> SuggestForAsync(
        string search, IReadOnlyList<CategoryTreeDto> nodes, CancellationToken ct)
    {
        var rows = await products.SuggestAsync(search, nodes.Select(n => n.Id).ToList(), SuggestQuery.MaxResults, ct);
        var words = SearchTextNormalizer.Words(search);
        var categories = nodes
            .Where(n =>
            {
                var nameWords = SearchTextNormalizer.Words(n.Name);
                return words.All(w => nameWords.Any(nw => nw.StartsWith(w, StringComparison.Ordinal)));
            })
            .Take(MaxCategorySuggestions)
            .Select(n => new CategorySuggestionDto(n.Id, n.Name, n.Path))
            .ToList();
        return (rows, categories);
    }

    /// <summary>
    /// מילון תיקון הכתיב מה-Cache: המילים מטקסט החיפוש של המוצרים המוצגים ומשמות הקטגוריות המוצגות. העץ נקרא בתוך
    /// הטעינה, כדי שמילון שנשמר תחת גרסה חדשה של ה-Cache ייבנה מהעץ של אותה גרסה.
    /// </summary>
    private Task<IReadOnlyCollection<string>> GetSearchVocabularyAsync(CancellationToken ct) =>
        cache.GetSearchVocabularyAsync(async token =>
        {
            var nodes = Flatten(await GetCategoryTreeAsync(token)).ToList();
            var texts = await products.ListPublicSearchTextsAsync(nodes.Select(n => n.Id).ToList(), token);
            return SearchSpelling.VocabularyOf(texts.Concat(nodes.Select(n => n.Name)));
        }, ct);

    /// <summary>
    /// מוצר מוצג = מפורסם ושייך לפחות לקטגוריה מוצגת אחת, אותו כלל כמו ברשימה. הקטגוריה של העמוד (פירורי הלחם,
    /// סדר המאפיינים והמוצרים הדומים) היא הקטגוריה הראשית אם היא מוצגת, אחרת קטגוריה מוצגת אחרת של המוצר.
    /// ה-Slugs נשמרים באותיות קטנות: בקשה באותיות אחרות, או דרך Slug ישן, מקבלת הפניה לכתובת המדויקת, כדי שלכל
    /// מוצר תהיה כתובת אחת. העמוד המלא נטען רק אחרי שהוחלט שהמוצר מוצג.
    /// </summary>
    public async Task<ProductPageResult> GetProductPageAsync(string slug, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(slug) || slug.Length > ProductPaths.MaxSlugLength)
        {
            return new ProductPageResult.NotFound([]);
        }

        var (product, otherPage) = await FindFollowingRedirectsAsync(slug.ToLowerInvariant(), ct);
        if (otherPage is not null)
        {
            return new ProductPageResult.MovedTo(otherPage);
        }

        if (product is null)
        {
            return new ProductPageResult.NotFound([]);
        }

        var nodes = Flatten(await GetCategoryTreeAsync(ct)).ToList();
        var visibleCategories = nodes.Where(n => product.CategoryIds.Contains(n.Id)).ToList();
        var category = visibleCategories.FirstOrDefault(n => n.Id == product.PrimaryCategoryId)
                       ?? visibleCategories.FirstOrDefault();

        if (product.Status != ProductStatus.Published || category is null)
        {
            var similarFrom = category ?? nodes.FirstOrDefault(n => n.Id == product.PrimaryCategoryId);
            return new ProductPageResult.NotFound(await GetSimilarAsync(similarFrom, nodes, ct));
        }

        if (!string.Equals(product.Slug, slug, StringComparison.Ordinal))
        {
            return new ProductPageResult.Moved(product.Slug);
        }

        var row = await products.GetDetailsAsync(product.Id, ct);
        if (row is null)
        {
            return new ProductPageResult.NotFound([]);
        }

        var chain = SelfAndAncestors(category.Path, nodes);
        var bindings = await lookups.GetAttributeBindingsAsync(chain.Select(n => n.Id).ToList(), ct);
        var breadcrumbs = chain.Select(n => new BreadcrumbDto(n.Id, n.Name, n.Path)).ToList();

        var (similar, complete) = await GetRelatedAsync(product.Id, category, nodes, ct);
        return new ProductPageResult.Found(row.ToDetailsDto(breadcrumbs, bindings) with
        {
            SimilarProducts = similar,
            CompleteTheRoom = complete,
        });
    }

    /// <summary>
    /// המוצרים הקשורים בעמוד המוצר (F12). "השלימו את החדר" = רק מה שנבחר בניהול. "מוצרים דומים" = מה שנבחר בניהול, ואם
    /// יש פחות מ-8, השלמה מהמוצרים המומלצים בקטגוריה של המוצר. רק מוצרים מוצגים, בלי המוצר עצמו.
    /// </summary>
    private async Task<(IReadOnlyList<ProductCardDto> Similar, IReadOnlyList<ProductCardDto> Complete)> GetRelatedAsync(
        int productId, CategoryTreeDto category, IReadOnlyList<CategoryTreeDto> nodes, CancellationToken ct)
    {
        var visible = nodes.Select(n => n.Id).ToList();
        var links = await products.GetRelatedLinksAsync(productId, ct);
        var ids = links.Select(l => l.ProductId).Where(id => id != productId).Distinct().ToList();
        var cards = ids.Count == 0
            ? new Dictionary<int, ProductCardDto>()
            : (await products.QueryTopCardsAsync(new ProductFilter { VisibleCategoryIds = visible, OnlyIds = ids, Take = ids.Count }, ct))
                .ToDictionary(r => r.Id, r => r.ToCardDto());

        List<ProductCardDto> Of(RelatedProductType type) => links
            .Where(l => l.Type == type && cards.ContainsKey(l.ProductId))
            .Select(l => cards[l.ProductId])
            .DistinctBy(c => c.Id)
            .Take(SimilarProductsCount)
            .ToList();

        // מוצר שנבחר גם כמשלים וגם כדומה מוצג פעם אחת, ב"השלימו את החדר".
        var complete = Of(RelatedProductType.Complete);
        var similar = Of(RelatedProductType.Similar).Where(c => complete.All(x => x.Id != c.Id)).ToList();
        if (similar.Count < SimilarProductsCount)
        {
            var fill = await products.QueryTopCardsAsync(new ProductFilter
            {
                VisibleCategoryIds = visible,
                CategoryIds = Flatten([category]).Select(n => n.Id).ToList(),
                ExcludeIds = similar.Select(c => c.Id).Concat(complete.Select(c => c.Id)).Append(productId).ToList(),
                Take = SimilarProductsCount - similar.Count,
            }, ct);
            similar.AddRange(fill.Select(r => r.ToCardDto()));
        }

        return (similar, complete);
    }

    /// <summary>
    /// המוצר לפי ה-Slug, ואם אין כזה, לפי שרשרת ההפניות מכתובות ישנות (עד MaxRedirectHops), כך שהלקוח מקבל
    /// הפניה אחת ישירות לכתובת הסופית. מעגל, שרשרת ארוכה מדי, או הפניה לעמוד שאינו מוצר (למשל קטגוריה) = null.
    /// </summary>
    private async Task<(ProductLocatorRow? Product, string? OtherPage)> FindFollowingRedirectsAsync(string slug,
        CancellationToken ct)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = slug;
        for (var hop = 0; hop <= MaxRedirectHops; hop++)
        {
            var product = await products.FindBySlugAsync(current, ct);
            if (product is not null)
            {
                return (product, null);
            }

            if (!visited.Add(current))
            {
                return (null, null);
            }

            var target = await lookups.GetRedirectTargetAsync(ProductPaths.Of(current), ct);
            if (target is null)
            {
                return (null, null);
            }

            // מוצר שנמחק מפנה לקטגוריה הראשית שלו (D38): ההפניה מסתיימת בעמוד קטגוריה. כל יעד אחר = 404.
            if (!ProductPaths.TryGetSlug(target, out var next))
            {
                return (null, target.StartsWith(CategoryTree.PathPrefix, StringComparison.Ordinal) ? target : null);
            }

            current = next.ToLowerInvariant();
        }

        return (null, null);
    }

    /// <summary>
    /// עוקב אחרי ההפניות של /category/{path} (עד MaxRedirectHops), ומחזיר את הנתיב הראשון בשרשרת שהוא קטגוריה מוצגת;
    /// כתובת קיימת באותיות גדולות מקבלת את הנתיב באותיות קטנות.
    /// מעגל, יעד שאינו קטגוריה, או קטגוריה מוסתרת = null, וכך לא נחשפת הכתובת של קטגוריה מוסתרת.
    /// </summary>
    public async Task<string?> FindCategoryRedirectAsync(string path, CancellationToken ct)
    {
        var requested = path.Trim().Trim('/');
        var current = requested.ToLowerInvariant();
        if (current.Length == 0 || current.Length > MaxCategoryPathLength)
        {
            return null;
        }

        // A category exists at this path: no redirect, unless the address was written in capitals (one address
        // per category, like product slugs, D25).
        var visible = Flatten(await GetCategoryTreeAsync(ct)).Select(n => n.Path).ToHashSet(StringComparer.Ordinal);
        if (visible.Contains(current))
        {
            return string.Equals(requested, current, StringComparison.Ordinal) ? null : current;
        }

        var visited = new HashSet<string>(StringComparer.Ordinal);
        for (var hop = 0; hop < MaxRedirectHops && visited.Add(current); hop++)
        {
            var target = await lookups.GetRedirectTargetAsync(CategoryTree.PathPrefix + current, ct);
            if (target is null || !target.StartsWith(CategoryTree.PathPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            current = target[CategoryTree.PathPrefix.Length..];
            if (visible.Contains(current))
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>מחזיר את "מבצעי השבוע" מה-Cache, וטוען אותם מהמסד רק כשאין בו.</summary>
    public Task<IReadOnlyList<ProductCardDto>> GetWeeklyDealsAsync(CancellationToken ct) =>
        cache.GetWeeklyDealsAsync(LoadWeeklyDealsAsync, ct);

    /// <summary>
    /// שתי שאילתות במסד: המוצרים שסומנו "מבצע השבוע" (הנמכרים קודם), ואם חסר עד 8 — מוצרים במבצע שעוד לא נכללו.
    /// רק מוצרים שמוצגים באתר, בקטגוריות מוצגות.
    /// </summary>
    private async Task<IReadOnlyList<ProductCardDto>> LoadWeeklyDealsAsync(CancellationToken ct)
    {
        var nodes = Flatten(await GetCategoryTreeAsync(ct));
        var visible = nodes.Select(n => n.Id).ToList();
        var picked = await products.QueryTopCardsAsync(new ProductFilter
        {
            VisibleCategoryIds = visible,
            WithLabel = ProductLabels.WeeklyDeal,
            Sort = ProductSort.BestSelling,
            Take = WeeklyDealsCount,
        }, ct);

        var rows = picked.ToList();
        if (rows.Count < WeeklyDealsCount)
        {
            rows.AddRange(await products.QueryTopCardsAsync(new ProductFilter
            {
                VisibleCategoryIds = visible,
                OnSaleOnly = true,
                ExcludeIds = rows.Select(r => r.Id).ToList(),
                Sort = ProductSort.BestSelling,
                Take = WeeklyDealsCount - rows.Count,
            }, ct));
        }

        return rows.Select(r => r.ToCardDto()).ToList();
    }

    /// <summary>
    /// המוצרים הדומים בעמוד "המוצר אינו זמין": המוצרים המומלצים בקטגוריה של המוצר ובתתי-הקטגוריות שלה.
    /// בלי קטגוריה מוצגת אין מוצרים דומים.
    /// </summary>
    private async Task<IReadOnlyList<ProductCardDto>> GetSimilarAsync(CategoryTreeDto? category,
        IReadOnlyList<CategoryTreeDto> nodes, CancellationToken ct)
    {
        if (category is null)
        {
            return [];
        }

        var filter = new ProductFilter
        {
            VisibleCategoryIds = nodes.Select(n => n.Id).ToList(),
            CategoryIds = Flatten([category]).Select(n => n.Id).ToList(),
            Take = SimilarProductsCount,
        };
        var rows = await products.QueryTopCardsAsync(filter, ct);
        return rows.Select(r => r.ToCardDto()).ToList();
    }

    /// <summary>הקטגוריה לפי הנתיב שלה, עם כל תתי-הקטגוריות. null = בלי סינון. נתיב לא קיים או מוסתר = שגיאת קלט.</summary>
    private static IReadOnlyCollection<int>? ResolveCategory(string? path, IReadOnlyList<CategoryTreeDto> nodes)
    {
        if (path is null)
        {
            return null;
        }

        var node = nodes.FirstOrDefault(n => n.Path == path)
                   ?? throw new ValidationException(nameof(ProductQueryParameters.Category), "הקטגוריה לא נמצאה.");
        return Flatten([node]).Select(n => n.Id).ToList();
    }

    /// <summary>מוודא שכל המותגים שהתבקשו קיימים (R1: מזהים קיימים בלבד), ומחזיר אותם עם השם, למסנן המותג.</summary>
    private async Task<IReadOnlyList<BrandRow>> ResolveBrandsAsync(IReadOnlyCollection<int> brandIds, CancellationToken ct)
    {
        if (brandIds.Count == 0)
        {
            return [];
        }

        var distinct = brandIds.Distinct().ToList();
        var existing = await lookups.GetBrandsAsync(distinct, ct);
        if (existing.Count != distinct.Count)
        {
            throw new ValidationException(nameof(ProductQueryParameters.Brand), "אחד המותגים לא נמצא.");
        }

        return existing;
    }

    /// <summary>
    /// מתרגם "קוד:ערך" למסננים לפי סוג המאפיין: ערכים מרשימה (או ביניהם), כן/לא, או טווח מספרי.
    /// קוד לא מוכר, ערך שלא שייך למאפיין, או מאפיין טקסט (שלא מסננים לפיו) = שגיאת קלט.
    /// </summary>
    private async Task<ProductFilter> ResolveAttributesAsync(IReadOnlyList<string> tokens, ProductFilter filter, CancellationToken ct)
    {
        if (tokens.Count == 0)
        {
            return filter;
        }

        var parsed = tokens.Select(t => t.Split(':', 2)).Select(p => (Code: p[0], Value: p[1])).ToList();
        var attributes = (await lookups.GetAttributesByCodesAsync(parsed.Select(p => p.Code).Distinct().ToList(), ct))
            .ToDictionary(a => a.Code);

        var options = new List<OptionFilter>();
        var flags = new List<BoolFilter>();
        var ranges = new List<RangeFilter>();

        foreach (var group in parsed.GroupBy(p => p.Code))
        {
            if (!attributes.TryGetValue(group.Key, out var attribute))
            {
                throw AttrError($"המאפיין '{group.Key}' לא קיים.");
            }

            var values = group.Select(p => p.Value).ToList();
            switch (attribute.DataType)
            {
                case AttributeDataType.Option or AttributeDataType.MultiOption:
                    var optionIds = values.Select(v => int.TryParse(v, out var id) ? id : 0).ToList();
                    if (optionIds.Any(id => !attribute.OptionIds.Contains(id)))
                    {
                        throw AttrError($"ערך לא קיים במאפיין '{attribute.Code}'.");
                    }

                    options.Add(new OptionFilter(attribute.Id, optionIds.Distinct().ToList()));
                    break;

                // מסנן כן/לא הוא תיבת סימון אחת באתר: רק "true". "false" היה מסנן בלי שהלקוח יוכל לראות או לבטל אותו.
                case AttributeDataType.Boolean when values is ["true"]:
                    flags.Add(new BoolFilter(attribute.Id, true));
                    break;

                case AttributeDataType.Number when values is [var range] && TryParseRange(range, out var min, out var max):
                    ranges.Add(new RangeFilter(attribute.Id, min, max));
                    break;

                default:
                    throw AttrError($"אי אפשר לסנן כך לפי המאפיין '{attribute.Code}'.");
            }
        }

        return filter with { Options = options, Flags = flags, Ranges = ranges };
    }

    /// <summary>"3-6", "3-", "-6" או מספר בודד "4" (בדיוק). מחזיר false למינימום גדול מהמקסימום.</summary>
    private static bool TryParseRange(string text, out decimal? min, out decimal? max)
    {
        var parts = text.Split('-');
        min = Parse(parts[0]);
        max = parts.Length == 1 ? min : Parse(parts[1]);
        return parts.Length <= 2 && (min is not null || max is not null) && !(min > max);

        static decimal? Parse(string s) =>
            decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>שגיאת קלט בשדה attr.</summary>
    private static ValidationException AttrError(string message) => new(nameof(ProductQueryParameters.Attr), message);

    /// <summary>כל הצמתים בעץ, כולל הצאצאים, ברשימה שטוחה.</summary>
    private static IEnumerable<CategoryTreeDto> Flatten(IEnumerable<CategoryTreeDto> nodes) =>
        nodes.SelectMany(n => Flatten(n.Children).Prepend(n));

    /// <summary>
    /// שתי שאילתות: הקטגוריות המוצגות, והמחיר הנמוך הישיר לכל קטגוריה. העץ נבנה מהשורשים, כך שקטגוריה
    /// שהאב שלה מוסתר לא מופיעה, והמחירים שלה לא נספרים.
    /// </summary>
    private async Task<IReadOnlyList<CategoryTreeDto>> LoadCategoryTreeAsync(CancellationToken ct)
    {
        var rows = await categories.GetVisibleAsync(ct);
        var directPrices = (await categories.GetDirectMinPricesAsync(ct)).ToDictionary(p => p.CategoryId, p => p.MinPrice);
        var childrenOf = rows.Where(r => r.ParentId is not null).ToLookup(r => r.ParentId!.Value);

        return rows
            .Where(r => r.ParentId is null)
            .Select(root => BuildNode(root, parentPath: null, childrenOf, directPrices))
            .ToList()
            .AsReadOnly();
    }

    /// <summary>בונה צומת וכל תתי-העץ שלו. FromPrice הוא המינימום של המחיר הישיר ושל המחירים של הילדים.</summary>
    private static CategoryTreeDto BuildNode(CategoryRow row, string? parentPath, ILookup<int, CategoryRow> childrenOf,
        IReadOnlyDictionary<int, decimal> directPrices)
    {
        var path = parentPath is null ? row.Slug : $"{parentPath}/{row.Slug}";

        // לקריאה בלבד: אותו עץ משותף לכל הבקשות מה-Cache, ואסור שמישהו ישנה אותו.
        var children = childrenOf[row.Id]
            .Select(child => BuildNode(child, path, childrenOf, directPrices))
            .ToList()
            .AsReadOnly();

        var prices = children
            .Select(c => c.FromPrice)
            .Append(directPrices.TryGetValue(row.Id, out var direct) ? direct : null)
            .Where(p => p is not null);

        return new CategoryTreeDto(row.Id, row.Name, row.Slug, path, row.ImageUrl, row.ShowInMenu, prices.Min(), children,
            row.BannerUrl, row.TopText, row.SeoTitle, row.SeoDescription);
    }
}
