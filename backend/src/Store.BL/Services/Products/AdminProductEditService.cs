using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Mapping;
using Store.BL.Results;
using Store.BL.Services.Attributes;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Products;

/// <summary>
/// עריכת מוצר אחד בממשק הניהול (T-42, F26, R6, R7, D39): יצירה, עדכון, שכפול, שחזור גרסה מהיומן, מחיקה וניקוי היומן.
/// </summary>
public interface IAdminProductEditService
{
    /// <summary>יוצר מוצר (טיוטה או מפורסם). 422 כשהנתונים לא מתאימים. קלט לא תקין זורק ValidationException.</summary>
    Task<ProductResult<AdminProductDto>> CreateAsync(SaveProductRequest request, string actor, CancellationToken ct);

    /// <summary>
    /// מעדכן מוצר מהטופס. שינוי כתובת של מוצר שכבר פורסם רושם הפניה 301. 404; 409 עם המצב העדכני כשהמוצר או וריאציה
    /// שלו השתנו; 422.
    /// </summary>
    Task<ProductResult<AdminProductDto>> UpdateAsync(int id, SaveProductRequest request, string actor, CancellationToken ct);

    /// <summary>יוצר טיוטה עם כל הנתונים של המוצר: "(עותק)" בשם, בלי מק"טים, ומלאי 0. 404 או 422.</summary>
    Task<ProductResult<AdminProductDto>> DuplicateAsync(int id, string actor, CancellationToken ct);

    /// <summary>
    /// משחזר גרסה מהיומן: הכול חוץ מהמלאי והסטטוס הנוכחיים (D39). 404 (מוצר או רשומה), 409, או 422 (למשל רשומה בלי
    /// גרסה, או מק"ט שנתפס מאז).
    /// </summary>
    Task<ProductResult<AdminProductDto>> RestoreAsync(int id, long entryId, RestoreProductRequest request, string actor,
        CancellationToken ct);

    /// <summary>מחיקה קבועה, כמו במחיקה מהרשימה (D38). Success(null); 404; 409 עם המצב העדכני.</summary>
    Task<ProductResult<AdminProductDto?>> DeleteAsync(int id, string? rowVersion, string actor, CancellationToken ct);

    /// <summary>מוחק מהיומן רשומות בנות יותר מ-90 יום. מחזיר כמה נמחקו.</summary>
    Task<int> PurgeHistoryAsync(CancellationToken ct);
}

/// <summary>
/// כל שמירה בטרנזקציה אחת: המוצר עם כל הרשימות שלו, ההפניות, הניתוק של וריאציות שנמחקו מההזמנות, ורשומה ביומן עם
/// הגרסה המלאה. ה-Cache של הקטלוג ולוח הבקרה מתנקה רק אחרי הצלחה.
/// </summary>
public sealed class AdminProductEditService(
    IAdminProductRepository products,
    IAdminChangeLogRepository changeLog,
    IAdminCategoryRepository categories,
    IAttributeQueryService attributeQuery,
    IAdminProductCommandService bulk,
    ITransactionRunner transactions,
    ICatalogCache catalogCache,
    IDashboardCache dashboardCache,
    IValidator<SaveProductRequest> saveValidator,
    IValidator<RestoreProductRequest> restoreValidator,
    ILogger<AdminProductEditService> logger) : IAdminProductEditService
{
    private const string CopySuffix = " (עותק)";

    /// <summary>השמירה נכשלה: מבטל את כל הטרנזקציה. Reason = התנגשות RowVersion, או מק"ט/כתובת שנתפסו.</summary>
    private sealed class SaveFailedException(ProductSaveResult reason) : Exception
    {
        public ProductSaveResult Reason { get; } = reason;
    }

    /// <summary>שמירה של מוצר חדש, עם רשומת Created ביומן.</summary>
    public async Task<ProductResult<AdminProductDto>> CreateAsync(SaveProductRequest request, string actor, CancellationToken ct)
    {
        await saveValidator.EnsureValidAsync(request, ct);
        return await SaveAsync(null, request, "Created", actor, reference: null, ct);
    }

    /// <summary>RowVersion חובה; השמירה עצמה ב-SaveAsync.</summary>
    public async Task<ProductResult<AdminProductDto>> UpdateAsync(int id, SaveProductRequest request, string actor,
        CancellationToken ct)
    {
        await saveValidator.EnsureValidAsync(request, ct);
        RequireRowVersion(request.RowVersion);
        return await SaveAsync(id, request, "Updated", actor, reference: null, ct);
    }

    /// <summary>
    /// הבקשה נבנית מהמוצר הקיים. מאפיינים וערכים מוסתרים שיש במקור מותרים גם בעותק (D37). המלאי מתאפס, כי לעותק (למשל
    /// דגם בצבע אחר) אין עדיין פריטים במחסן; וריאציה בייצור לפי הזמנה נשארת כך.
    /// </summary>
    public async Task<ProductResult<AdminProductDto>> DuplicateAsync(int id, string actor, CancellationToken ct)
    {
        var source = await products.FindForEditAsync(id, tracking: false, ct);
        if (source is null)
        {
            return new ProductResult<AdminProductDto>.NotFound();
        }

        var name = source.Name.Length + CopySuffix.Length > 200 ? source.Name[..(200 - CopySuffix.Length)] : source.Name;
        var copy = AdminProductMapping.ToRequest(AdminProductMapping.ToDto(source)) with
        {
            Name = name + CopySuffix,
            Sku = "",
            Slug = null,
            Status = nameof(ProductStatus.Draft),
            Variants = source.Variants.OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
                .Select(v => new ProductVariantData(null, "", v.Price, v.SalePrice, v.Stock is null ? null : 0, v.IsAvailable,
                    v.LeadTimeMinDays, v.LeadTimeMaxDays,
                    v.AttributeValues.Select(a => new VariantOptionData(a.AttributeId, a.OptionId)).ToList(), null))
                .ToList(),
            Addons = source.Addons.OrderBy(a => a.SortOrder).ThenBy(a => a.Id)
                .Select(a => new ProductAddonData(null, a.Name, a.PriceDelta, a.IsActive)).ToList(),
        };

        var result = await SaveAsync(null, copy, "Duplicated", actor, reference: source, ct);
        if (result is ProductResult<AdminProductDto>.Success success)
        {
            logger.LogInformation("Product {SourceId} duplicated as {ProductId}", id, success.Value.Id);
        }

        return result;
    }

    /// <summary>
    /// הבקשה נבנית מהגרסה שביומן, עם הסטטוס והמלאי הנוכחיים. וריאציה שעדיין קיימת נשארת עם המלאי שלה; וריאציה שנמחקה
    /// מאז נוצרת מחדש עם מלאי 0 (או בייצור לפי הזמנה, כמו שהייתה).
    /// </summary>
    public async Task<ProductResult<AdminProductDto>> RestoreAsync(int id, long entryId, RestoreProductRequest request,
        string actor, CancellationToken ct)
    {
        await restoreValidator.EnsureValidAsync(request, ct);
        var entry = await changeLog.GetAsync(ProductHistory.EntityType, id, entryId, ct);
        var current = entry is null ? null : await products.FindForEditAsync(id, tracking: false, ct);
        if (entry is null || current is null)
        {
            return new ProductResult<AdminProductDto>.NotFound();
        }

        if (ProductHistory.ReadSnapshot(entry.DiffJson) is not { } snapshot)
        {
            return new ProductResult<AdminProductDto>.Invalid("entryId",
                "לרשומה הזו אין גרסה לשחזור (פעולה על כמה מוצרים או מחיקה).");
        }

        var variants = current.Variants.ToDictionary(v => v.Id);
        var addons = current.Addons.Select(a => a.Id).ToHashSet();
        var restored = snapshot with
        {
            Status = current.Status.ToString(),
            RowVersion = request.RowVersion,
            Variants = (snapshot.Variants ?? [])
                .Select(v => v.Id is { } variantId && variants.TryGetValue(variantId, out var live)
                    ? v with { Stock = live.Stock, RowVersion = RowVersions.Encode(live.RowVersion) }
                    : v with { Id = null, RowVersion = null, Stock = v.Stock is null ? null : 0 })
                .ToList(),
            Addons = (snapshot.Addons ?? []).Select(a => a.Id is { } addonId && addons.Contains(addonId) ? a : a with { Id = null })
                .ToList(),
        };

        // גרסה ישנה נבדקת כמו כל שמירה: ייתכן שמאז השתנו המאפיינים של הקטגוריה, או שקטגוריה נמחקה.
        await saveValidator.EnsureValidAsync(restored, ct);
        return await SaveAsync(id, restored, "Restored", actor, reference: current, ct);
    }

    /// <summary>דרך פעולת ה-Bulk על מוצר אחד, כדי שמחיקה מהטופס ומהרשימה יתנהגו בדיוק אותו דבר.</summary>
    public async Task<ProductResult<AdminProductDto?>> DeleteAsync(int id, string? rowVersion, string actor, CancellationToken ct)
    {
        RequireRowVersion(rowVersion);
        var result = await bulk.BulkAsync(
            new BulkProductActionRequest(BulkProductActions.Delete, [new BulkProductItem(id, rowVersion!)], null, null), actor, ct);
        switch (result.Results[0].Result)
        {
            case BulkItemResults.Deleted:
                return new ProductResult<AdminProductDto?>.Success(null);
            case BulkItemResults.NotFound:
                return new ProductResult<AdminProductDto?>.NotFound();
            default:
                var current = await products.FindForEditAsync(id, tracking: false, ct);
                return current is null
                    ? new ProductResult<AdminProductDto?>.NotFound()
                    : new ProductResult<AdminProductDto?>.Conflict(AdminProductMapping.ToDto(current));
        }
    }

    /// <summary>פעולה אחת במסד.</summary>
    public async Task<int> PurgeHistoryAsync(CancellationToken ct)
    {
        var deleted = await changeLog.PurgeAsync(DateTime.UtcNow - ProductHistory.Retention, ct);
        if (deleted > 0)
        {
            logger.LogInformation("Change log cleanup removed {Count} entries", deleted);
        }

        return deleted;
    }

    /// <summary>
    /// הבדיקות שלא תלויות במצב המוצר (קטגוריות, מאפיינים, מותג, מוצרים קשורים, מק"טים תפוסים) לפני הטרנזקציה, ואז
    /// בטרנזקציה: טעינה, בדיקת RowVersion של המוצר ושל כל וריאציה, בדיקה מול המאפיינים, כתובת, החלה ושמירה, הפניות
    /// ורשומה ביומן. reference = מוצר שהמאפיינים והערכים המוסתרים שלו מותרים (בשכפול ובשחזור).
    /// </summary>
    private async Task<ProductResult<AdminProductDto>> SaveAsync(int? id, SaveProductRequest r, string action, string actor,
        Product? reference, CancellationToken ct)
    {
        var status = AdminProductQueryParametersValidator.ParseStatus(r.Status)!.Value;
        var saleType = ProductEditRules.ParseSaleType(r.SaleType)!.Value;
        var primary = r.PrimaryCategoryId ?? r.CategoryIds![0];
        var categoryIds = new[] { primary }.Concat(r.CategoryIds!.Where(c => c != primary)).ToList();

        if (id is null && (r.Variants ?? []).Any(v => v.Id is not null))
        {
            return new ProductResult<AdminProductDto>.Invalid(nameof(r.Variants), "במוצר חדש שולחים וריאציות בלי Id.");
        }

        if (await CheckReferencesAsync(id, r, categoryIds, ct) is { } referenceProblem)
        {
            return referenceProblem;
        }

        var form = (await attributeQuery.GetProductFormAsync(categoryIds, ct))!;
        var expected = id is null ? null : RowVersions.Decode(r.RowVersion);

        try
        {
            var result = await transactions.RunAsync<ProductResult<AdminProductDto>>(async token =>
            {
                products.ClearTracking();
                var now = DateTime.UtcNow;
                Product product;
                SaveProductRequest? before = null;
                if (id is null)
                {
                    product = new Product { CreatedAt = now };
                }
                else
                {
                    var found = await products.FindForEditAsync(id.Value, tracking: true, token);
                    if (found is null)
                    {
                        return new ProductResult<AdminProductDto>.NotFound();
                    }

                    if (IsStale(found, r, expected!))
                    {
                        return new ProductResult<AdminProductDto>.Conflict(AdminProductMapping.ToDto(found));
                    }

                    product = found;
                    before = AdminProductMapping.ToRequest(AdminProductMapping.ToDto(product));
                }

                var published = ProductFormRules.RequiresPublishFields(status);
                if (ProductFormRules.Check(r, published, saleType, form, reference ?? (id is null ? null : product)) is { } problem)
                {
                    return new ProductResult<AdminProductDto>.Invalid(problem.Field, problem.Message);
                }

                var slug = await ChooseSlugAsync(id, r, product, token);
                if (slug is null)
                {
                    return new ProductResult<AdminProductDto>.Invalid(nameof(r.Slug), "הכתובת כבר תפוסה על ידי מוצר אחר.");
                }

                var oldSlug = id is null ? null : product.Slug;
                var wasPublic = id is not null && product.Status != ProductStatus.Draft;
                var kept = (r.Variants ?? []).Where(v => v.Id is not null).Select(v => v.Id!.Value).ToHashSet();
                await products.DetachVariantsAsync(product.Variants.Where(v => !kept.Contains(v.Id)).Select(v => v.Id).ToList(), token);
                await ReleaseMovedSkusAsync(product, r, token);

                Apply(product, r, slug, status, saleType, categoryIds, actor, now);
                if (id is null)
                {
                    products.Add(product);
                }

                // הכתובת הישנה תמיד נשארת כהפניה (F36), גם בטיוטה, כי ייתכן שהמוצר פורסם בעבר. כתובת שמוצגת באתר מפסיקה
                // להיות הפניה של מוצר אחר; טיוטה לא מוחקת הפניה חיה, רק כשהיא מתפרסמת.
                var isPublic = status != ProductStatus.Draft;
                if (oldSlug is not null && oldSlug != slug)
                {
                    await products.AddRedirectAsync(ProductPaths.Of(oldSlug), ProductPaths.Of(slug), now, token, takeOverNewPath: isPublic);
                }
                else if (isPublic && (oldSlug is null || !wasPublic))
                {
                    await products.RemoveRedirectsFromAsync(ProductPaths.Of(slug), token);
                }

                await SaveOrAbortAsync(token);
                var after = AdminProductMapping.ToDto(product);
                var snapshot = AdminProductMapping.ToRequest(after);
                changeLog.Add(new AdminChangeLog
                {
                    EntityType = ProductHistory.EntityType,
                    EntityId = product.Id,
                    EntityName = product.Name.Length > 200 ? product.Name[..200] : product.Name,
                    Action = action,
                    DiffJson = ProductHistory.Serialize(ProductHistory.Diff(before, snapshot), snapshot),
                    ChangedBy = actor,
                    ChangedAt = now,
                });
                await SaveOrAbortAsync(token);
                return new ProductResult<AdminProductDto>.Success(after);
            }, ct);

            if (result is ProductResult<AdminProductDto>.Success saved)
            {
                catalogCache.Invalidate();
                dashboardCache.Invalidate();
                logger.LogInformation("Product {ProductId} {Action} by admin", saved.Value.Id, action);
            }

            return result;
        }
        catch (SaveFailedException failed)
        {
            products.ClearTracking();
            return await AfterFailedSaveAsync(id, r, categoryIds, expected, failed.Reason, ct);
        }
    }

    /// <summary>
    /// אחרי שמירה שנכשלה: מוצר שנמחק = 404; מוצר או וריאציה שהשתנו = 409 עם המצב העדכני; קשר שנמחק באותו רגע = 422
    /// עם הסבר; ואחרת (אינדקס ייחודי) בודקים שוב מה נתפס: מק"ט על השדה שלו, ואם לא — הכתובת.
    /// </summary>
    private async Task<ProductResult<AdminProductDto>> AfterFailedSaveAsync(int? id, SaveProductRequest r,
        IReadOnlyList<int> categoryIds, byte[]? expected, ProductSaveResult reason, CancellationToken ct)
    {
        if (id is not null)
        {
            var current = await products.FindForEditAsync(id.Value, tracking: false, ct);
            if (current is null)
            {
                return new ProductResult<AdminProductDto>.NotFound();
            }

            if (reason == ProductSaveResult.Concurrency || IsStale(current, r, expected!))
            {
                return new ProductResult<AdminProductDto>.Conflict(AdminProductMapping.ToDto(current));
            }
        }

        if (await CheckReferencesAsync(id, r, categoryIds, ct) is { } problem)
        {
            return problem;
        }

        return reason == ProductSaveResult.Missing
            ? new ProductResult<AdminProductDto>.Invalid("Product",
                "קטגוריה, מותג, מוצר קשור או ערך של מאפיין נמחקו באותו רגע. יש לטעון את הטופס מחדש.")
            : new ProductResult<AdminProductDto>.Invalid(nameof(r.Slug), "הכתובת נתפסה באותו רגע על ידי מוצר אחר.");
    }

    /// <summary>
    /// החלפת מק"טים בין וריאציות של אותו מוצר (או מק"ט שעובר מווריאציה שנמחקת לחדשה): בשמירה אחת שני העדכונים מתנגשים
    /// באינדקס הייחודי. לכן קודם מרוקנים את המק"ט של הווריאציות שמק"ט שלהן עובר לווריאציה אחרת (מק"ט ריק מחוץ לאינדקס,
    /// D39) ושומרים, ורק אז מחילים את הטופס. הכול באותה טרנזקציה.
    /// </summary>
    private async Task ReleaseMovedSkusAsync(Product product, SaveProductRequest r, CancellationToken ct)
    {
        var wanted = (r.Variants ?? []).Select(v => (v.Id, Sku: ProductEditRules.NormalizeSku(v.Sku)))
            .Where(v => v.Sku.Length > 0).ToList();
        var holders = product.Variants
            .Where(v => v.NormalizedSku.Length > 0 && wanted.Any(w => w.Sku == v.NormalizedSku && w.Id != v.Id))
            .ToList();
        if (holders.Count == 0)
        {
            return;
        }

        foreach (var holder in holders)
        {
            holder.Sku = "";
            holder.NormalizedSku = "";
        }

        await SaveOrAbortAsync(ct);
    }

    /// <summary>
    /// קטגוריות קיימות, מותג קיים, מוצרים קשורים קיימים (ולא המוצר עצמו), ומק"טים שלא תפוסים במוצר אחר. null = תקין.
    /// </summary>
    private async Task<ProductResult<AdminProductDto>.Invalid?> CheckReferencesAsync(int? id, SaveProductRequest r,
        IReadOnlyList<int> categoryIds, CancellationToken ct)
    {
        var all = (await categories.ListAsync(ct)).Select(c => c.Id).ToHashSet();
        if (categoryIds.FirstOrDefault(c => !all.Contains(c)) is var missing and > 0)
        {
            return new(nameof(r.CategoryIds), $"הקטגוריה {missing} לא נמצאה.");
        }

        if (r.BrandId is { } brandId && !await products.BrandExistsAsync(brandId, ct))
        {
            return new(nameof(r.BrandId), "המותג לא נמצא.");
        }

        var related = (r.Related ?? []).Select(x => x.ProductId).Distinct().ToList();
        if (id is not null && related.Contains(id.Value))
        {
            return new(nameof(r.Related), "מוצר לא יכול להיות קשור לעצמו.");
        }

        var existing = await products.FindExistingIdsAsync(related, ct);
        if (related.FirstOrDefault(x => !existing.Contains(x)) is var missingProduct and > 0)
        {
            return new(nameof(r.Related), $"המוצר הקשור {missingProduct} לא נמצא.");
        }

        var skus = new[] { r.Sku }.Concat((r.Variants ?? []).Select(v => v.Sku))
            .Select(ProductEditRules.NormalizeSku).Where(s => s.Length > 0).Distinct().ToList();
        var taken = await products.FindTakenSkusAsync(skus, id, ct);
        if (taken.Count > 0)
        {
            var field = ProductEditRules.NormalizeSku(r.Sku) == taken[0]
                ? nameof(r.Sku)
                : $"Variants[{(r.Variants ?? []).ToList().FindIndex(v => ProductEditRules.NormalizeSku(v.Sku) == taken[0])}].Sku";
            return new(field, $"המק\"ט {taken[0]} כבר קיים במוצר אחר.");
        }

        return null;
    }

    /// <summary>
    /// הכתובת: מה שהמנהלת כתבה (באותיות קטנות), אם לא תפוסה; בלי כתובת, בעדכון נשארת הקיימת וביצירה נוצרת מהשם (תעתיק,
    /// D39) עם סיומת פנויה. null = הכתובת שנכתבה תפוסה.
    /// </summary>
    private async Task<string?> ChooseSlugAsync(int? id, SaveProductRequest r, Product product, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.Slug))
        {
            return id is null ? await ProductSlugs.PickFreeAsync(products, r.Name, null, ct) : product.Slug;
        }

        var slug = r.Slug.Trim().ToLowerInvariant();
        if (slug == product.Slug)
        {
            return slug;
        }

        var taken = await products.FindSlugsStartingWithAsync(slug, id, ct);
        return taken.Contains(slug) ? null : slug;
    }

    /// <summary>
    /// המוצר השתנה מאז שנטען (RowVersion), או שאחת הווריאציות שנשלחו השתנתה (למשל מלאי שירד בהזמנה) או נמחקה. אז
    /// השמירה הייתה דורסת שינוי שהמנהלת לא ראתה.
    /// </summary>
    private static bool IsStale(Product product, SaveProductRequest r, byte[] expected)
    {
        if (!product.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return true;
        }

        var variants = product.Variants.ToDictionary(v => v.Id);
        return (r.Variants ?? []).Where(v => v.Id is not null).Any(v =>
            !variants.TryGetValue(v.Id!.Value, out var live)
            || !live.RowVersion.AsSpan().SequenceEqual(RowVersions.Decode(v.RowVersion)));
    }

    /// <summary>
    /// מעתיק את הטופס למוצר הטעון. כל רשימה מסונכרנת לפי מפתח (וריאציה ותוספת לפי Id, אפשרות מחיר וערך לפי מאפיין וערך),
    /// כדי שמזהים שסלים משתמשים בהם יישארו, ושורה עם אותו מפתח לא תימחק ותיווצר מחדש באותה שמירה. בסוף מחושבים מחדש
    /// המחיר, הזמינות וטקסט החיפוש.
    /// </summary>
    private static void Apply(Product product, SaveProductRequest r, string slug, ProductStatus status, SaleType saleType,
        IReadOnlyList<int> categoryIds, string actor, DateTime now)
    {
        product.Name = r.Name!.Trim();
        product.Sku = (r.Sku ?? "").Trim();
        product.NormalizedSku = ProductEditRules.NormalizeSku(r.Sku);
        product.Slug = slug;
        product.ShortLine = Clean(r.ShortLine);
        product.Description = Html(r.Description);
        product.CareInstructions = Html(r.CareInstructions);
        product.BrandId = r.BrandId;
        product.PrimaryCategoryId = categoryIds[0];
        product.SaleType = saleType;
        product.Status = status;
        product.Labels = (r.Labels ?? []).Select(l => ProductEditRules.ParseLabel(l)!.Value)
            .Aggregate(ProductLabels.None, (all, l) => all | l);
        product.WarrantyYears = r.WarrantyYears;
        product.LeadTimeMinDays = r.LeadTimeMinDays;
        product.LeadTimeMaxDays = r.LeadTimeMaxDays;
        product.Width = r.Width;
        product.Depth = r.Depth;
        product.Height = r.Height;
        product.DeliveryFee = r.DeliveryFee!.Value;
        product.VideoUrl = Clean(r.VideoUrl);
        product.SeoTitle = Clean(r.SeoTitle);
        product.SeoDescription = Clean(r.SeoDescription);

        Sync(product.Categories, categoryIds, c => c.CategoryId, id => id,
            id => new ProductCategory { CategoryId = id, ProductId = product.Id }, (_, _) => { });

        var variants = r.Variants ?? [];
        product.Variants.RemoveAll(v => variants.All(x => x.Id != v.Id));
        for (var i = 0; i < variants.Count; i++)
        {
            var data = variants[i];
            var variant = data.Id is { } variantId ? product.Variants.First(v => v.Id == variantId) : null;
            if (variant is null)
            {
                variant = new ProductVariant { CreatedAt = now };
                product.Variants.Add(variant);
            }

            variant.Sku = (data.Sku ?? "").Trim();
            variant.NormalizedSku = ProductEditRules.NormalizeSku(data.Sku);
            variant.Price = data.Price ?? 0;
            variant.SalePrice = data.SalePrice;
            variant.Stock = data.Stock;
            variant.IsAvailable = data.IsAvailable ?? true;
            variant.LeadTimeMinDays = data.LeadTimeMinDays;
            variant.LeadTimeMaxDays = data.LeadTimeMaxDays;
            variant.SortOrder = i;
            variant.UpdatedAt = now;
            Sync(variant.AttributeValues, data.Options ?? [], v => v.AttributeId, o => o.AttributeId,
                o => new VariantAttributeValue { AttributeId = o.AttributeId, OptionId = o.OptionId },
                (value, o) => value.OptionId = o.OptionId);
        }

        var priceOptions = (r.PriceOptions ?? []).Select((o, i) => (Data: o, Order: i)).ToList();
        Sync(product.PriceOptions, priceOptions, o => (o.AttributeId, o.OptionId), x => (x.Data.AttributeId, x.Data.OptionId),
            x => new ProductPriceOption { AttributeId = x.Data.AttributeId, OptionId = x.Data.OptionId },
            (option, x) =>
            {
                option.PriceDelta = x.Data.PriceDelta;
                option.IsAvailable = x.Data.IsAvailable;
                option.SortOrder = x.Order;
            });

        var addons = r.Addons ?? [];
        product.Addons.RemoveAll(a => addons.All(x => x.Id != a.Id));
        for (var i = 0; i < addons.Count; i++)
        {
            var addon = addons[i].Id is { } addonId ? product.Addons.FirstOrDefault(a => a.Id == addonId) : null;
            if (addon is null)
            {
                addon = new ProductAddon();
                product.Addons.Add(addon);
            }

            addon.Name = addons[i].Name!.Trim();
            addon.PriceDelta = addons[i].PriceDelta;
            addon.IsActive = addons[i].IsActive;
            addon.SortOrder = i;
        }

        // שורה לכל ערך מהרשימה, או שורה אחת (OptionId = null) למספר, כן/לא וטקסט.
        var values = (r.Attributes ?? [])
            .SelectMany(a => a.OptionIds is { Count: > 0 } ids
                ? ids.Select(id => (a.AttributeId, OptionId: (int?)id, Number: (decimal?)null, Bool: (bool?)null, Text: (string?)null))
                : [(a.AttributeId, OptionId: (int?)null, a.Number, a.Bool, Text: Clean(a.Text))])
            .ToList();
        Sync(product.AttributeValues, values, v => (v.AttributeId, v.OptionId), x => (x.AttributeId, x.OptionId),
            x => new ProductAttributeValue { AttributeId = x.AttributeId, OptionId = x.OptionId },
            (value, x) =>
            {
                value.NumberValue = x.Number;
                value.BoolValue = x.Bool;
                value.TextValue = x.Text;
            });

        var images = r.Images ?? [];
        var main = images.Any(i => i.IsMain) ? images.First(i => i.IsMain) : images.FirstOrDefault();
        product.Images.Clear();
        product.Images.AddRange(images.Select((image, i) => new ProductImage
        {
            Url = image.Url!.Trim(),
            Alt = Clean(image.Alt),
            SortOrder = i,
            IsMain = ReferenceEquals(image, main),
            OptionId = image.OptionId,
        }));

        var related = (r.Related ?? []).Select((x, i) => (x.ProductId, Type: ProductEditRules.ParseRelatedType(x.Type)!.Value, Order: i))
            .ToList();
        Sync(product.RelatedProducts, related, x => (x.RelatedProductId, x.Type), x => (x.ProductId, x.Type),
            x => new RelatedProduct { RelatedProductId = x.ProductId, Type = x.Type },
            (link, x) => link.SortOrder = x.Order);

        product.RecalculateFromVariants();
        product.UpdateSearchText();
        product.UpdatedAt = now;
        product.UpdatedBy = actor;
    }

    /// <summary>
    /// מסנכרן רשימה טעונה מול הרשימה החדשה לפי מפתח: מוחק מה שלא נשלח, מעדכן את הקיים, ומוסיף את החדש.
    /// </summary>
    private static void Sync<TEntity, TData, TKey>(List<TEntity> current, IEnumerable<TData> wanted, Func<TEntity, TKey> entityKey,
        Func<TData, TKey> dataKey, Func<TData, TEntity> create, Action<TEntity, TData> update) where TKey : notnull
    {
        var byKey = wanted.GroupBy(dataKey).ToDictionary(g => g.Key, g => g.First());
        current.RemoveAll(e => !byKey.ContainsKey(entityKey(e)));
        foreach (var (key, data) in byKey)
        {
            var entity = current.FirstOrDefault(e => EqualityComparer<TKey>.Default.Equals(entityKey(e), key));
            if (entity is null)
            {
                entity = create(data);
                current.Add(entity);
            }

            update(entity, data);
        }
    }

    /// <summary>טקסט בלי רווחים מסביב, או null כשהוא ריק.</summary>
    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>HTML מהעורך, אחרי סינון התגיות המותרות (כמו בעמודי התוכן, D35), או null כשלא נשאר תוכן.</summary>
    private static string? Html(string? html) => ContentRules.SanitizeHtml(html) is { Length: > 0 } clean ? clean : null;

    /// <summary>RowVersion חובה בעדכון ובמחיקה. חסר או לא תקין = ValidationException.</summary>
    private static void RequireRowVersion(string? rowVersion)
    {
        if (RowVersions.Decode(rowVersion) is null)
        {
            throw new Exceptions.ValidationException("RowVersion", "חסר RowVersion תקין. יש לטעון את המוצר מחדש.");
        }
    }

    /// <summary>שומר, וזורק SaveFailedException כדי לבטל את כל הטרנזקציה (כולל ההפניות והניתוק מההזמנות).</summary>
    private async Task SaveOrAbortAsync(CancellationToken ct)
    {
        var saved = await products.TrySaveInTransactionAsync(ct);
        if (saved != ProductSaveResult.Saved)
        {
            throw new SaveFailedException(saved);
        }
    }
}

/// <summary>בחירת כתובת פנויה למוצר מהשם שלו (D39).</summary>
internal static class ProductSlugs
{
    /// <summary>
    /// התעתיק של השם (או "product" כשלא נשאר ממנו כלום), ואם הוא תפוס הסיומת הפנויה הראשונה: -2, -3 וכן הלאה. כתובת
    /// ישנה של מוצר אחר (שיש ממנה הפניה) נחשבת תפוסה, כדי שהמוצר החדש לא יסתיר את ההפניה.
    /// </summary>
    public static async Task<string> PickFreeAsync(IAdminProductRepository products, string? name, int? exceptProductId,
        CancellationToken ct)
    {
        var slug = Transliteration.ToSlug(name);
        if (slug.Length == 0)
        {
            slug = "product";
        }

        var taken = (await products.FindSlugsStartingWithAsync(slug, exceptProductId, ct))
            .Concat(await products.FindRedirectedSlugsStartingWithAsync(slug, ct))
            .ToHashSet();
        if (!taken.Contains(slug))
        {
            return slug;
        }

        var n = 2;
        while (taken.Contains($"{slug}-{n}"))
        {
            n++;
        }

        return $"{slug}-{n}";
    }
}
