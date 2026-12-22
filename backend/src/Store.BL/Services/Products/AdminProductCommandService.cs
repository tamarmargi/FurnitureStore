using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Products;

/// <summary>פעולות על כמה מוצרים יחד בממשק הניהול (F26, R8, D38).</summary>
public interface IAdminProductCommandService
{
    /// <summary>
    /// מריץ פעולה על עד 100 מוצרים. כל מוצר מעובד לבד (Partial Success), והתוצאה מפרטת לכל מוצר: updated עם ה-RowVersion
    /// החדש, deleted, notFound, conflict או invalid עם הסבר. קלט לא תקין (או קטגוריה שלא קיימת) זורק ValidationException.
    /// </summary>
    Task<BulkUpdateResultDto> BulkAsync(BulkProductActionRequest request, string actor, CancellationToken ct);
}

/// <summary>
/// כל מוצר נטען, נבדק מול ה-RowVersion שהמנהלת ראתה, ונשמר לבד (מחיקה בטרנזקציה משלה), יחד עם רשומה ביומן השינויים
/// (R7, בלי גרסה לשחזור). אחרי השינויים ה-Cache של הקטלוג ושל לוח הבקרה מתנקים.
/// </summary>
public sealed class AdminProductCommandService(
    IAdminProductRepository products,
    IAdminChangeLogRepository changeLog,
    IAdminCategoryRepository categories,
    ITransactionRunner transactions,
    ICatalogCache catalogCache,
    IDashboardCache dashboardCache,
    IValidator<BulkProductActionRequest> validator,
    ILogger<AdminProductCommandService> logger) : IAdminProductCommandService
{
    private const int MaxAttempts = 3;

    private enum Outcome { Updated, Deleted, NotFound, Conflict, Busy, Invalid }

    /// <summary>מה קרה למוצר אחד. Status ו-RowVersion = המצב אחרי העדכון, או העדכני כשלא עודכן.</summary>
    private sealed record Attempt(Outcome Outcome, ProductStatus? Status = null, byte[]? RowVersion = null, string? Error = null);

    /// <summary>השמירה של מחיקה נכשלה: מבטל את הטרנזקציה (כולל ההפניה והניתוק מההזמנות).</summary>
    private sealed class SaveFailedException : Exception;

    /// <summary>הקטגוריה נבדקת פעם אחת לפני הכול; אחר כך מוצר אחרי מוצר.</summary>
    public async Task<BulkUpdateResultDto> BulkAsync(BulkProductActionRequest request, string actor, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var tree = new CategoryTree((await categories.ListAsync(ct)).Select(c => (c.Id, c.ParentId, c.Slug)));
        if (request.CategoryId is { } categoryId && !tree.Contains(categoryId))
        {
            throw new Exceptions.ValidationException(nameof(request.CategoryId), "הקטגוריה לא נמצאה.");
        }

        var results = new List<BulkItemResultDto>(request.Items!.Count);
        try
        {
            await RunItemsAsync(request, actor, tree, results, ct);
        }
        finally
        {
            // גם כשהלולאה נעצרה באמצע (ביטול הבקשה), מה שכבר נשמר צריך להופיע באתר: העץ ("החל מ"), המסננים ולוח
            // הבקרה (מוצרים שאזלו).
            if (results.Any(r => r.Result is BulkItemResults.Updated or BulkItemResults.Deleted))
            {
                catalogCache.Invalidate();
                dashboardCache.Invalidate();
            }
        }

        var done = results.Count(r => r.Result is BulkItemResults.Updated or BulkItemResults.Deleted);
        logger.LogInformation("Bulk product action {Action} by admin: {Done} done, {Failed} not done",
            request.Action, done, results.Count - done);
        return new BulkUpdateResultDto(done, results.Count - done, results);
    }

    /// <summary>מוצר אחרי מוצר, ותוצאה לכל אחד ב-results.</summary>
    private async Task RunItemsAsync(BulkProductActionRequest request, string actor, CategoryTree tree,
        List<BulkItemResultDto> results, CancellationToken ct)
    {
        foreach (var item in request.Items!)
        {
            var expected = RowVersions.Decode(item.RowVersion)!;
            var attempt = request.Action == BulkProductActions.Delete
                ? await DeleteAsync(item.Id, expected, tree, () => LogEntry(item.Id, request, actor), ct)
                : await ApplyAsync(item.Id, expected, product => Change(product, request, actor),
                    () => LogEntry(item.Id, request, actor), ct);
            results.Add(attempt.Outcome switch
            {
                Outcome.Updated => new BulkItemResultDto(item.Id, BulkItemResults.Updated,
                    RowVersion: RowVersions.Encode(attempt.RowVersion!), CurrentStatus: attempt.Status?.ToString()),
                Outcome.Deleted => new BulkItemResultDto(item.Id, BulkItemResults.Deleted),
                Outcome.NotFound => new BulkItemResultDto(item.Id, BulkItemResults.NotFound),
                Outcome.Conflict => new BulkItemResultDto(item.Id, BulkItemResults.Conflict,
                    CurrentStatus: attempt.Status?.ToString(), Error: "המוצר עודכן בינתיים. יש לטעון את הרשימה מחדש."),
                Outcome.Busy => new BulkItemResultDto(item.Id, BulkItemResults.Conflict,
                    CurrentStatus: attempt.Status?.ToString(), Error: "המלאי של המוצר התעדכן באותו רגע. אפשר לנסות שוב."),
                _ => new BulkItemResultDto(item.Id, BulkItemResults.Invalid,
                    CurrentStatus: attempt.Status?.ToString(), Error: attempt.Error),
            });
        }
    }

    /// <summary>מוסיף לרשומה את שם המוצר, כדי שהיומן המרכזי יציג אותו גם אחרי מחיקה או שינוי שם (D70).</summary>
    private static AdminChangeLog Named(AdminChangeLog entry, string name)
    {
        entry.EntityName = name.Length > 200 ? name[..200] : name;
        return entry;
    }

    /// <summary>
    /// רשומה ביומן של המוצר: הפעולה (Bulk.ChangePrice וכו') והאחוז או הקטגוריה, בלי גרסה לשחזור (רק טופס העריכה שומר
    /// גרסה מלאה).
    /// </summary>
    private static AdminChangeLog LogEntry(int productId, BulkProductActionRequest request, string actor)
    {
        var changes = new List<ProductChangeDto>();
        if (request.Percent is { } percent)
        {
            changes.Add(new ProductChangeDto("percent", null, percent.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (request.CategoryId is { } categoryId)
        {
            changes.Add(new ProductChangeDto("categoryId", null, categoryId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        return new AdminChangeLog
        {
            EntityType = ProductHistory.EntityType,
            EntityId = productId,
            Action = "Bulk." + char.ToUpperInvariant(request.Action![0]) + request.Action[1..],
            DiffJson = ProductHistory.Serialize(changes, snapshot: null),
            ChangedBy = actor,
            ChangedAt = DateTime.UtcNow,
        };
    }

    /// <summary>
    /// השינוי עצמו על מוצר טעון. מחזיר הסבר כשהפעולה לא מתאימה למוצר (ואז לא נשמר כלום), או null כשהשינוי בוצע.
    /// </summary>
    private static string? Change(Product product, BulkProductActionRequest request, string actor)
    {
        var error = request.Action switch
        {
            BulkProductActions.ChangePrice => ChangePrices(product, request.Percent!.Value),
            BulkProductActions.SetSale => SetSale(product, request.Percent!.Value),
            BulkProductActions.RemoveSale => RemoveSale(product),
            BulkProductActions.AddCategory => AddCategory(product, request.CategoryId!.Value),
            BulkProductActions.RemoveCategory => RemoveCategory(product, request.CategoryId!.Value),
            BulkProductActions.MoveCategory => MoveCategory(product, request.CategoryId!.Value),
            BulkProductActions.Hide => SetVisibility(product, ProductStatus.Hidden),
            BulkProductActions.Show => SetVisibility(product, ProductStatus.Published),
            _ => throw new InvalidOperationException($"Unhandled bulk action {request.Action}."),
        };

        if (error is null)
        {
            // גם כשרק וריאציות או שיוכים השתנו, שורת המוצר מתעדכנת, וה-RowVersion שלו מתקדם.
            product.UpdatedBy = actor;
            product.UpdatedAt = DateTime.UtcNow;
        }

        return error;
    }

    /// <summary>כל הווריאציות, מחירי המבצע ואפשרויות המחיר באותו אחוז (D38). לא במוצר "מחיר לפי הצעה".</summary>
    private static string? ChangePrices(Product product, decimal percent)
    {
        if (product.SaleType == SaleType.Quote)
        {
            return "למוצר \"מחיר לפי הצעה\" אין מחיר באתר.";
        }

        foreach (var variant in product.Variants)
        {
            variant.Price = BulkPricing.ChangePrice(variant.Price, percent);
            if (variant.SalePrice is { } sale)
            {
                variant.SalePrice = BulkPricing.ChangePrice(sale, percent);
                // אחרי העיגול מבצע יכול להשתוות למחיר; מבצע כזה כבר לא מבצע, ולא נשאר שמור בלי שיראו אותו.
                if (variant.SalePrice >= variant.Price)
                {
                    variant.SalePrice = null;
                }
            }
        }

        foreach (var option in product.PriceOptions)
        {
            option.PriceDelta = BulkPricing.ChangeDelta(option.PriceDelta, percent);
        }

        product.RecalculateFromVariants();
        return null;
    }

    /// <summary>מחיר מבצע לכל וריאציה לפי אחוז ההנחה מהמחיר שלה. המבצעים קבועים, בלי תאריכים (D11).</summary>
    private static string? SetSale(Product product, decimal discountPercent)
    {
        if (product.SaleType == SaleType.Quote)
        {
            return "למוצר \"מחיר לפי הצעה\" אין מחיר באתר, ולכן גם לא מבצע.";
        }

        foreach (var variant in product.Variants)
        {
            variant.SalePrice = BulkPricing.SalePrice(variant.Price, discountPercent);
        }

        product.RecalculateFromVariants();
        return null;
    }

    /// <summary>מחיר המבצע מתאפס בכל הווריאציות.</summary>
    private static string? RemoveSale(Product product)
    {
        foreach (var variant in product.Variants)
        {
            variant.SalePrice = null;
        }

        product.RecalculateFromVariants();
        return null;
    }

    /// <summary>שיוך נוסף; מוצר שכבר בקטגוריה נשאר כמו שהוא.</summary>
    private static string? AddCategory(Product product, int categoryId)
    {
        if (product.Categories.All(c => c.CategoryId != categoryId))
        {
            product.Categories.Add(new ProductCategory { CategoryId = categoryId, ProductId = product.Id });
        }

        return null;
    }

    /// <summary>
    /// הסרת השיוך. מוצר לא נשאר בלי קטגוריה; כשהוסרה הקטגוריה הראשית, הראשית הופכת לקטגוריה הנשארת עם המזהה הנמוך.
    /// </summary>
    private static string? RemoveCategory(Product product, int categoryId)
    {
        var link = product.Categories.FirstOrDefault(c => c.CategoryId == categoryId);
        if (link is null)
        {
            return product.PrimaryCategoryId == categoryId
                ? "זו הקטגוריה הראשית של המוצר. יש להעביר אותו לקטגוריה אחרת."
                : "המוצר לא נמצא בקטגוריה הזו.";
        }

        var remaining = product.Categories.Where(c => c.CategoryId != categoryId).Select(c => c.CategoryId).ToList();
        if (remaining.Count == 0)
        {
            return "זו הקטגוריה היחידה של המוצר. מוצר חייב להיות בקטגוריה אחת לפחות.";
        }

        product.Categories.Remove(link);
        if (product.PrimaryCategoryId == categoryId)
        {
            product.PrimaryCategoryId = remaining.Min();
        }

        return null;
    }

    /// <summary>הקטגוריה החדשה מחליפה את כל השיוכים והופכת לראשית.</summary>
    private static string? MoveCategory(Product product, int categoryId)
    {
        foreach (var link in product.Categories.Where(c => c.CategoryId != categoryId).ToList())
        {
            product.Categories.Remove(link);
        }

        if (product.Categories.Count == 0)
        {
            product.Categories.Add(new ProductCategory { CategoryId = categoryId, ProductId = product.Id });
        }

        product.PrimaryCategoryId = categoryId;
        return null;
    }

    /// <summary>הסתרה והצגה רק בין "מוצג" ל"מוסתר". טיוטה מתפרסמת מטופס העריכה, שבודק את שדות החובה (D38).</summary>
    private static string? SetVisibility(Product product, ProductStatus target)
    {
        if (product.Status == ProductStatus.Draft)
        {
            return "זו טיוטה. מפרסמים אותה מטופס העריכה, שבודק את שדות החובה.";
        }

        product.Status = target;
        return null;
    }

    /// <summary>
    /// עדכון של מוצר אחד: טוען, משווה RowVersion, משנה ושומר. שמירה שנכשלה כי וריאציה השתנתה במקביל (למשל תשלום שהוריד
    /// מלאי) נוסה שוב, עד 3 פעמים; מוצר שהשתנה בעצמו = Conflict. הרשומה ביומן נשמרת יחד עם השינוי (log נקרא בכל ניסיון,
    /// כי ניסיון שנכשל מנקה את מה שנוסף).
    /// </summary>
    private async Task<Attempt> ApplyAsync(int id, byte[] expected, Func<Product, string?> change, Func<AdminChangeLog> log,
        CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            products.ClearTracking();
            var product = await products.FindForUpdateAsync(id, ct);
            if (product is null)
            {
                return new Attempt(Outcome.NotFound);
            }

            if (!product.RowVersion.AsSpan().SequenceEqual(expected))
            {
                return new Attempt(Outcome.Conflict, product.Status, product.RowVersion);
            }

            if (change(product) is { } error)
            {
                return new Attempt(Outcome.Invalid, product.Status, product.RowVersion, error);
            }

            changeLog.Add(Named(log(), product.Name));
            var saved = await products.TrySaveChangesAsync(ct);
            if (saved == ProductSaveResult.Saved)
            {
                return new Attempt(Outcome.Updated, product.Status, product.RowVersion);
            }

            var state = await products.GetStateAsync(id, ct);
            if (saved == ProductSaveResult.Rejected)
            {
                return state is null
                    ? new Attempt(Outcome.NotFound)
                    : new Attempt(Outcome.Conflict, state.Value.Status, state.Value.RowVersion);
            }

            if (state is null)
            {
                return new Attempt(Outcome.NotFound);
            }

            if (!state.Value.RowVersion.AsSpan().SequenceEqual(expected))
            {
                return new Attempt(Outcome.Conflict, state.Value.Status, state.Value.RowVersion);
            }
        }

        products.ClearTracking();
        return new Attempt(Outcome.Busy);
    }

    /// <summary>
    /// מחיקה קבועה בטרנזקציה אחת (D38): ההזמנות מאבדות רק את הקישור (השם והמחיר נשמרים בהן), השורות בסלים נמחקות עם
    /// הווריאציות, והכתובת של המוצר מפנה (301) לקטגוריה הראשית שלו. רשומת המחיקה נשארת ביומן עד שהוא מתנקה (90 יום).
    /// </summary>
    private async Task<Attempt> DeleteAsync(int id, byte[] expected, CategoryTree tree, Func<AdminChangeLog> log,
        CancellationToken ct)
    {
        try
        {
            return await transactions.RunAsync(async token =>
            {
                products.ClearTracking();
                var product = await products.FindForDeleteAsync(id, token);
                if (product is null)
                {
                    return new Attempt(Outcome.NotFound);
                }

                if (!product.RowVersion.AsSpan().SequenceEqual(expected))
                {
                    return new Attempt(Outcome.Conflict, product.Status, product.RowVersion);
                }

                await products.DetachForDeleteAsync(id, token);
                if (tree.Contains(product.PrimaryCategoryId))
                {
                    await products.AddRedirectAsync(ProductPaths.Of(product.Slug), tree.UrlOf(product.PrimaryCategoryId),
                        DateTime.UtcNow, token);
                }

                products.Remove(product);
                // רשומה חדשה בכל ניסיון: ניסיון חוזר של ה-Execution Strategy לא מקבל אובייקט שכבר נשמר (עם Id).
                changeLog.Add(Named(log(), product.Name));
                if (await products.TrySaveChangesAsync(token) != ProductSaveResult.Saved)
                {
                    throw new SaveFailedException();
                }

                return new Attempt(Outcome.Deleted);
            }, ct);
        }
        catch (SaveFailedException)
        {
            products.ClearTracking();
            var state = await products.GetStateAsync(id, ct);
            return state is null
                ? new Attempt(Outcome.NotFound)
                : new Attempt(Outcome.Conflict, state.Value.Status, state.Value.RowVersion);
        }
    }
}
