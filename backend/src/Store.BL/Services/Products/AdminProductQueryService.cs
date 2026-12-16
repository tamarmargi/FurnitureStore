using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Mapping;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Products;

/// <summary>
/// קריאת המוצרים בממשק הניהול (F26, R9): רשימה עם חיפוש, סינון, מיון ודפדוף בשרת; מוצר לטופס העריכה, היומן שלו, כתובת
/// מוצעת והשילובים של "צור את כל השילובים" (T-42).
/// </summary>
public interface IAdminProductQueryService
{
    /// <summary>עמוד אחד של מוצרים, כולל טיוטות ומוסתרים. קלט לא תקין (או קטגוריה שלא קיימת) זורק ValidationException.</summary>
    Task<PagedResult<AdminProductListItemDto>> ListAsync(AdminProductQueryParameters query, CancellationToken ct);

    /// <summary>מוצר עם כל הנתונים לטופס העריכה, או null.</summary>
    Task<AdminProductDto?> GetAsync(int id, CancellationToken ct);

    /// <summary>יומן השינויים של המוצר ב-90 הימים האחרונים, מהחדש לישן (R7). null כשאין מוצר כזה.</summary>
    Task<IReadOnlyList<ProductHistoryEntryDto>?> GetHistoryAsync(int id, CancellationToken ct);

    /// <summary>כתובת מוצעת מהשם (תעתיק, D39) שעוד לא תפוסה. excludeId = המוצר שנערך, שהכתובת שלו לא נחשבת תפוסה.</summary>
    Task<SlugSuggestionDto> SuggestSlugAsync(string? name, int? excludeId, CancellationToken ct);

    /// <summary>
    /// כל השילובים של הערכים שנבחרו, עם מק"ט מוצע לכל אחד (D39). ערך שלא שייך למאפיין זורק ValidationException.
    /// </summary>
    Task<IReadOnlyList<VariantCombinationDto>> GetVariantCombinationsAsync(VariantCombinationsRequest request, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository. כל הסינון והדפדוף במסד.</summary>
public sealed class AdminProductQueryService(
    IAdminProductRepository products,
    IAdminCategoryRepository categories,
    IAdminAttributeRepository attributes,
    IAdminChangeLogRepository changeLog,
    IValidator<AdminProductQueryParameters> validator,
    IValidator<VariantCombinationsRequest> combinationsValidator) : IAdminProductQueryService
{
    private const int MaxHistoryEntries = 200;

    /// <summary>קטגוריה = היא וכל תתי-הקטגוריות שלה, גם מוסתרות. בלי מיון: האחרונים שעודכנו קודם.</summary>
    public async Task<PagedResult<AdminProductListItemDto>> ListAsync(AdminProductQueryParameters query, CancellationToken ct)
    {
        await validator.EnsureValidAsync(query, ct);

        IReadOnlyCollection<int>? categoryIds = null;
        if (query.CategoryId is { } categoryId)
        {
            var tree = new CategoryTree((await categories.ListAsync(ct)).Select(c => (c.Id, c.ParentId, c.Slug)));
            if (!tree.Contains(categoryId))
            {
                throw new Exceptions.ValidationException(nameof(query.CategoryId), "הקטגוריה לא נמצאה.");
            }

            categoryIds = tree.SubtreeOf(categoryId).ToList();
        }

        var sort = query.Sort?.ToLowerInvariant() switch
        {
            "createdat" => AdminProductSort.CreatedAt,
            "name" => AdminProductSort.Name,
            "sku" => AdminProductSort.Sku,
            "price" => AdminProductSort.Price,
            _ => AdminProductSort.UpdatedAt,
        };

        var filter = new AdminProductFilter
        {
            Search = string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim(),
            CategoryIds = categoryIds,
            Statuses = query.Status.Select(s => AdminProductQueryParametersValidator.ParseStatus(s)!.Value).Distinct().ToList(),
            Stock = query.Stock?.ToLowerInvariant() switch
            {
                "instock" => AdminStockFilter.InStock,
                "outofstock" => AdminStockFilter.OutOfStock,
                _ => AdminStockFilter.All,
            },
            Sort = sort,
            Descending = query.Dir is null
                ? sort is not (AdminProductSort.Name or AdminProductSort.Sku)
                : query.Dir.Equals("desc", StringComparison.OrdinalIgnoreCase),
            Skip = query.Skip,
            Take = query.PageSize,
        };

        var page = await products.QueryAsync(filter, ct);
        return new PagedResult<AdminProductListItemDto>(page.Items.Select(ToListItem).ToList(), query.Page, query.PageSize,
            page.Total);
    }

    /// <summary>הגרף המלא, בלי מעקב.</summary>
    public async Task<AdminProductDto?> GetAsync(int id, CancellationToken ct) =>
        await products.FindForEditAsync(id, tracking: false, ct) is { } product ? AdminProductMapping.ToDto(product) : null;

    /// <summary>עד 200 רשומות. CanRestore רק ברשומה שיש בה גרסה מלאה (שמירה מהטופס, שכפול או שחזור).</summary>
    public async Task<IReadOnlyList<ProductHistoryEntryDto>?> GetHistoryAsync(int id, CancellationToken ct)
    {
        if (await products.GetStateAsync(id, ct) is null)
        {
            return null;
        }

        var entries = await changeLog.ListAsync(ProductHistory.EntityType, id, DateTime.UtcNow - ProductHistory.Retention,
            MaxHistoryEntries, ct);
        return entries
            .Select(e => new ProductHistoryEntryDto(e.Id, e.Action, e.ChangedBy, e.ChangedAt, ProductHistory.ReadChanges(e.DiffJson),
                ProductHistory.ReadSnapshot(e.DiffJson) is not null))
            .ToList();
    }

    /// <summary>דרך אותה בחירה של כתובת פנויה שהשמירה משתמשת בה.</summary>
    public async Task<SlugSuggestionDto> SuggestSlugAsync(string? name, int? excludeId, CancellationToken ct) =>
        new(await ProductSlugs.PickFreeAsync(products, name, excludeId, ct));

    /// <summary>
    /// מכפלה של הערכים לפי סדר המאפיינים. המק"ט = המק"ט של המוצר וקוד לכל ערך (תעתיק של השם, עד 6 תווים; ערך בלי קוד, או
    /// שני ערכים עם אותו קוד באותו מאפיין, מקבלים את המזהה שלהם), עד 64 תווים.
    /// </summary>
    public async Task<IReadOnlyList<VariantCombinationDto>> GetVariantCombinationsAsync(VariantCombinationsRequest request,
        CancellationToken ct)
    {
        await combinationsValidator.EnsureValidAsync(request, ct);
        var requested = request.Attributes!;
        var options = (await attributes.GetOptionsAsync(requested.Select(a => a.AttributeId).ToList(), ct))
            .ToDictionary(o => o.Id);

        var levels = new List<IReadOnlyList<(VariantCombinationOptionDto Option, string Code)>>();
        foreach (var attribute in requested)
        {
            var chosen = new List<OptionRow>();
            foreach (var optionId in attribute.OptionIds!)
            {
                if (!options.TryGetValue(optionId, out var option) || option.AttributeId != attribute.AttributeId)
                {
                    throw new Exceptions.ValidationException(nameof(request.Attributes), $"הערך {optionId} לא שייך למאפיין {attribute.AttributeId}.");
                }

                chosen.Add(option);
            }

            var codes = chosen.ToDictionary(o => o.Id, o => Transliteration.ToCode(o.Label));
            var duplicates = codes.Values.GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
            levels.Add(chosen
                .Select(o => (new VariantCombinationOptionDto(attribute.AttributeId, o.Id, o.Label),
                    codes[o.Id].Length == 0 || duplicates.Contains(codes[o.Id]) ? codes[o.Id] + o.Id : codes[o.Id]))
                .ToList());
        }

        var baseSku = (request.Sku ?? "").Trim();
        IEnumerable<List<(VariantCombinationOptionDto Option, string Code)>> combinations = [[]];
        foreach (var level in levels)
        {
            combinations = combinations.SelectMany(c => level.Select(o => c.Append(o).ToList())).ToList();
        }

        return combinations
            .Select(c =>
            {
                var sku = string.Join('-', new[] { baseSku }.Concat(c.Select(o => o.Code)).Where(p => p.Length > 0));
                return new VariantCombinationDto(sku.Length > 64 ? sku[..64] : sku, c.Select(o => o.Option).ToList());
            })
            .ToList();
    }

    /// <summary>שורה ברשימה.</summary>
    private static AdminProductListItemDto ToListItem(AdminProductListRow r) => new(
        r.Id, r.Name, r.Sku, r.Slug, r.MainImageUrl, r.PrimaryCategoryId, r.PrimaryCategoryName, r.SaleType.ToString(),
        r.MinPrice, r.MaxPrice, r.EffectiveMinPrice, r.IsOnSale, r.IsInStock, r.TrackedStock, r.HasMadeToOrder,
        r.Status.ToString(), r.UpdatedAt, r.UpdatedBy, RowVersions.Encode(r.RowVersion));
}
