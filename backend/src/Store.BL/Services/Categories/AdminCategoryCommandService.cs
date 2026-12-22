using System.Data;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Categories;
using Store.BL.Mapping;
using Store.BL.Results;
using Store.BL.Services.ChangeLog;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Categories;

/// <summary>עריכת עץ הקטגוריות בממשק הניהול (F27): יצירה, עדכון והעברה, סדר, ומחיקה עם העברת המוצרים (D36).</summary>
public interface IAdminCategoryCommandService
{
    /// <summary>יוצר קטגוריה. 422 כשהעומק עובר 3 או שהכתובת תפוסה. קלט לא תקין זורק ValidationException.</summary>
    Task<CategoryResult<AdminCategoryDto>> CreateAsync(SaveCategoryRequest request, CancellationToken ct);

    /// <summary>מעדכן קטגוריה, ואם השתנו האב או הכתובת גם מעביר אותה ורושם הפניות 301. 404, 409 עם המצב העדכני, או 422.</summary>
    Task<CategoryResult<AdminCategoryDto>> UpdateAsync(int id, SaveCategoryRequest request, CancellationToken ct);

    /// <summary>
    /// מוחק קטגוריה. כשיש בה מוצרים, תתי-קטגוריות או קופונים, הם עוברים ל-targetId (חובה במקרה כזה). 404, 409 או 422.
    /// </summary>
    Task<CategoryResult<AdminCategoryDto>> DeleteAsync(int id, string? rowVersion, int? targetId, CancellationToken ct);

    /// <summary>קובע סדר חדש לתתי-הקטגוריות של אב אחד. 409 עם העץ העדכני כשהרשימה לא תואמת את העץ.</summary>
    Task<CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>> ReorderAsync(ReorderCategoriesRequest request,
        CancellationToken ct);
}

/// <summary>
/// מימוש מעל העץ כולו (קטן), בטרנזקציה אחת לכל פעולה. ה-Cache של הקטלוג (עץ, "החל מ", מסננים) מתנקה רק אחרי שמירה.
/// </summary>
public sealed class AdminCategoryCommandService(
    IAdminCategoryRepository categories,
    ITransactionRunner transactions,
    ICatalogCache catalogCache,
    IValidator<SaveCategoryRequest> saveValidator,
    IValidator<ReorderCategoriesRequest> reorderValidator,
    IChangeRecorder changes,
    ILogger<AdminCategoryCommandService> logger) : IAdminCategoryCommandService
{
    /// <summary>השמירה נכשלה (RowVersion או Slug שנתפס באותו רגע): מבטל את הטרנזקציה, והתוצאה נקבעת אחרי טעינה מחדש.</summary>
    private sealed class SaveFailedException : Exception;

    /// <summary>
    /// קטגוריה חדשה בסוף הרשימה של האב כשלא נשלח סדר. הפניה ישנה מהכתובת שלה (למשל מקטגוריה שנמחקה) נמחקת, כדי
    /// שהקטגוריה החדשה תוצג ולא תופנה.
    /// </summary>
    public async Task<CategoryResult<AdminCategoryDto>> CreateAsync(SaveCategoryRequest request, CancellationToken ct)
    {
        await saveValidator.EnsureValidAsync(request, ct);
        var slug = NormalizeSlug(request.Slug);

        var result = await RunAsync<CategoryResult<AdminCategoryDto>>(async token =>
        {
            var all = await categories.LoadAllForUpdateAsync(token);
            var tree = TreeOf(all);
            if (CheckPlacement(tree, id: null, request.ParentId, slug) is { } invalid)
            {
                return invalid;
            }

            var category = new Category();
            Apply(category, request, slug);
            category.SortOrder = request.SortOrder
                ?? all.Where(c => c.ParentId == request.ParentId).Select(c => c.SortOrder + 10).DefaultIfEmpty(10).Max();
            categories.Add(category);
            await SaveOrAbortAsync(token);
            // The id is known only now: the log entry is saved in the same transaction, right after.
            changes.Record(ChangeLogTypes.Category, category.Id, category.Name, ChangeLogActions.Created,
                FieldChanges.Between(null, Describe(category, all)));
            await SaveOrAbortAsync(token);

            tree = TreeOf(all.Append(category));
            await categories.RemoveRedirectsFromAsync(tree.UrlOf(category.Id), token);
            return new CategoryResult<AdminCategoryDto>.Success(AdminCategoryMapping.ToDetails(category, tree.PathOf(category.Id)));
        }, ct);

        return result ?? new CategoryResult<AdminCategoryDto>.Invalid(nameof(request.Slug), SlugTakenMessage);
    }

    /// <summary>
    /// העברה לאב אחר מעבירה את כל תתי-העץ; העומק נבדק על הגובה של תתי-העץ. שינוי כתובת או אב רושם הפניה 301 לכל
    /// כתובת שהשתנתה (גם של תתי-הקטגוריות), כדי לא לאבד את המיקום בחיפוש (D36).
    /// </summary>
    public async Task<CategoryResult<AdminCategoryDto>> UpdateAsync(int id, SaveCategoryRequest request, CancellationToken ct)
    {
        await saveValidator.EnsureValidAsync(request, ct);
        var expected = RequireRowVersion(request.RowVersion);
        var slug = NormalizeSlug(request.Slug);

        var result = await RunAsync<CategoryResult<AdminCategoryDto>>(async token =>
        {
            var all = await categories.LoadAllForUpdateAsync(token);
            var category = all.FirstOrDefault(c => c.Id == id);
            if (category is null)
            {
                return new CategoryResult<AdminCategoryDto>.NotFound();
            }

            var tree = TreeOf(all);
            if (!category.RowVersion.AsSpan().SequenceEqual(expected))
            {
                return new CategoryResult<AdminCategoryDto>.Conflict(AdminCategoryMapping.ToDetails(category, tree.PathOf(id)));
            }

            if (CheckPlacement(tree, id, request.ParentId, slug) is { } invalid)
            {
                return invalid;
            }

            var oldUrls = tree.UrlsOfSubtree(id);
            var before = Describe(category, all);
            Apply(category, request, slug);
            changes.Record(ChangeLogTypes.Category, id, category.Name, ChangeLogActions.Updated,
                FieldChanges.Between(before, Describe(category, all)));
            var newTree = TreeOf(all);
            var moved = oldUrls
                .Where(u => newTree.UrlOf(u.Key) != u.Value)
                .ToDictionary(u => u.Value, u => newTree.UrlOf(u.Key));
            if (moved.Count > 0)
            {
                await categories.AddRedirectsAsync(moved, DateTime.UtcNow, token);
            }

            await SaveOrAbortAsync(token);
            return new CategoryResult<AdminCategoryDto>.Success(AdminCategoryMapping.ToDetails(category, newTree.PathOf(id)));
        }, ct);

        if (result is null)
        {
            return await AfterFailedSaveAsync(id, expected, nameof(request.Slug), SlugTakenMessage, ct);
        }

        if (result is CategoryResult<AdminCategoryDto>.Success success)
        {
            logger.LogInformation("Category {CategoryId} updated", success.Value.Id);
        }

        return result;
    }

    /// <summary>
    /// בטרנזקציה אחת: המוצרים והקופונים עוברים ליעד, תתי-הקטגוריות עוברות להיות תחתיו, נרשמות הפניות 301 (לקטגוריה
    /// שנמחקה: ליעד, או לאב כשהיא ריקה), והקטגוריה נמחקת עם שיוכי המאפיינים שלה.
    /// </summary>
    public async Task<CategoryResult<AdminCategoryDto>> DeleteAsync(int id, string? rowVersion, int? targetId,
        CancellationToken ct)
    {
        var expected = RequireRowVersion(rowVersion);

        var result = await RunAsync<CategoryResult<AdminCategoryDto>>(async token =>
        {
            var all = await categories.LoadAllForUpdateAsync(token);
            var category = all.FirstOrDefault(c => c.Id == id);
            if (category is null)
            {
                return new CategoryResult<AdminCategoryDto>.NotFound();
            }

            var tree = TreeOf(all);
            var deleted = AdminCategoryMapping.ToDetails(category, tree.PathOf(id));
            if (!category.RowVersion.AsSpan().SequenceEqual(expected))
            {
                return new CategoryResult<AdminCategoryDto>.Conflict(deleted);
            }

            var children = all.Where(c => c.ParentId == id).ToList();
            var (products, coupons) = await categories.CountReferencesAsync(id, token);
            var needsTarget = children.Count > 0 || products > 0 || coupons > 0;

            if (targetId is { } target)
            {
                if (CheckTarget(tree, id, target, children) is { } invalid)
                {
                    return invalid;
                }
            }
            else if (needsTarget)
            {
                return new CategoryResult<AdminCategoryDto>.Invalid("TargetCategoryId",
                    $"בקטגוריה יש {products} מוצרים, {children.Count} תתי-קטגוריות ו-{coupons} קופונים. יש לבחור לאן להעביר אותם.");
            }

            var redirectTo = targetId ?? category.ParentId;
            var oldUrls = tree.UrlsOfSubtree(id);
            if (targetId is { } to)
            {
                await categories.MoveReferencesAsync(id, to, token);
                foreach (var child in children)
                {
                    child.ParentId = to;
                }
            }

            var newTree = TreeOf(all.Where(c => c.Id != id));
            var redirects = oldUrls
                .Where(u => u.Key != id && newTree.UrlOf(u.Key) != u.Value)
                .ToDictionary(u => u.Value, u => newTree.UrlOf(u.Key));
            if (redirectTo is { } destination)
            {
                redirects[oldUrls[id]] = newTree.UrlOf(destination);
            }

            if (redirects.Count > 0)
            {
                await categories.AddRedirectsAsync(redirects, DateTime.UtcNow, token);
            }

            var removed = Describe(category, all).ToList();
            if (targetId is { } moveTo)
            {
                removed.Add(("המוצרים ותתי-הקטגוריות הועברו אל", all.FirstOrDefault(c => c.Id == moveTo)?.Name));
            }

            changes.Record(ChangeLogTypes.Category, id, category.Name, ChangeLogActions.Deleted,
                FieldChanges.Between(removed, null));
            categories.Remove(category);
            await SaveOrAbortAsync(token);
            return new CategoryResult<AdminCategoryDto>.Success(deleted);
        }, ct);

        if (result is null)
        {
            return await AfterFailedSaveAsync(id, expected, "TargetCategoryId",
                "הקטגוריות השתנו בזמן המחיקה. יש לטעון את העץ מחדש ולנסות שוב.", ct);
        }

        if (result is CategoryResult<AdminCategoryDto>.Success)
        {
            logger.LogInformation("Category {CategoryId} deleted, moved to {TargetCategoryId}", id, targetId);
        }

        return result;
    }

    /// <summary>הרשימה חייבת להכיל בדיוק את תתי-הקטגוריות של האב; הסדר נשמר כמרווחים של 10 (מקום להכנסה ידנית).</summary>
    public async Task<CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>> ReorderAsync(ReorderCategoriesRequest request,
        CancellationToken ct)
    {
        await reorderValidator.EnsureValidAsync(request, ct);

        var result = await RunAsync<CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>>(async token =>
        {
            var all = await categories.LoadAllForUpdateAsync(token);
            var siblings = all.Where(c => c.ParentId == request.ParentId).ToDictionary(c => c.Id);
            if (siblings.Count != request.Ids!.Count || request.Ids.Any(i => !siblings.ContainsKey(i)))
            {
                return new CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Conflict([]);
            }

            var order = string.Join(", ", siblings.Values.OrderBy(c => c.SortOrder).ThenBy(c => c.Id).Select(c => c.Name));
            for (var i = 0; i < request.Ids.Count; i++)
            {
                siblings[request.Ids[i]].SortOrder = (i + 1) * 10;
            }

            var parent = all.FirstOrDefault(c => c.Id == request.ParentId);
            changes.Record(ChangeLogTypes.Category, parent?.Id ?? 0, parent?.Name ?? "הקטגוריות הראשיות", ChangeLogActions.Reordered,
                FieldChanges.Between([("סדר", order)], [("סדר", string.Join(", ", request.Ids.Select(i => siblings[i].Name)))]));
            await SaveOrAbortAsync(token);
            return new CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Success([]);
        }, ct);

        // העץ (העדכני או החדש) נטען אחרי הטרנזקציה, עם ספירת המוצרים.
        var tree = AdminCategoryMapping.ToTree(await categories.ListAsync(ct));
        return result is CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Success
            ? new CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Success(tree)
            : new CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Conflict(tree);
    }

    private const string SlugTakenMessage = "כבר יש קטגוריה עם הכתובת הזו באותו מקום בעץ.";

    /// <summary>
    /// מריץ את העבודה בטרנזקציה ומנקה את ה-Cache של הקטלוג אחרי הצלחה. null = השמירה נכשלה והטרנזקציה בוטלה.
    /// </summary>
    private async Task<T?> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) where T : class
    {
        try
        {
            // Serializable: העץ, הספירות והאבות שנבדקו לא משתנים עד סוף הטרנזקציה. בלי זה שתי העברות במקביל
            // (X תחת Y ו-Y תחת X) יכלו לעבור את הבדיקות וליצור מעגל או רמה רביעית. התנגשות = Deadlock, והעבודה רצה שוב.
            var result = await transactions.RunAsync(async token =>
            {
                categories.ClearTracking();
                return await work(token);
            }, IsolationLevel.Serializable, ct);

            if (result is CategoryResult<AdminCategoryDto>.Success or CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Success)
            {
                catalogCache.Invalidate();
            }

            return result;
        }
        catch (SaveFailedException)
        {
            categories.ClearTracking();
            return null;
        }
    }

    /// <summary>שומר, וזורק SaveFailedException כדי לבטל את כל הטרנזקציה (כולל ההפניות והעברת המוצרים).</summary>
    private async Task SaveOrAbortAsync(CancellationToken ct)
    {
        if (!await categories.TrySaveChangesAsync(ct))
        {
            throw new SaveFailedException();
        }
    }

    /// <summary>אחרי שמירה שנכשלה: אם הקטגוריה השתנתה = 409 עם המצב העדכני; נמחקה = 404; אחרת = כתובת שנתפסה (422).</summary>
    private async Task<CategoryResult<AdminCategoryDto>> AfterFailedSaveAsync(int id, byte[] expected, string field,
        string message, CancellationToken ct)
    {
        var current = await categories.GetAsync(id, ct);
        if (current is null)
        {
            return new CategoryResult<AdminCategoryDto>.NotFound();
        }

        if (!current.RowVersion.AsSpan().SequenceEqual(expected))
        {
            var tree = new CategoryTree((await categories.ListAsync(ct)).Select(r => (r.Id, r.ParentId, r.Slug)));
            return new CategoryResult<AdminCategoryDto>.Conflict(AdminCategoryMapping.ToDetails(current, tree.PathOf(id)));
        }

        return new CategoryResult<AdminCategoryDto>.Invalid(field, message);
    }

    /// <summary>
    /// אב קיים, לא הקטגוריה עצמה ולא אחת מתתי-הקטגוריות שלה, עד 3 רמות כולל כל תתי-העץ, וכתובת פנויה אצל האב.
    /// id = null ליצירה.
    /// </summary>
    private static CategoryResult<AdminCategoryDto>.Invalid? CheckPlacement(CategoryTree tree, int? id, int? parentId,
        string slug)
    {
        if (parentId is { } parent)
        {
            if (!tree.Contains(parent))
            {
                return new("ParentId", "קטגוריית האב לא נמצאה.");
            }

            if (id is { } self && tree.IsInSubtree(self, parent))
            {
                return new("ParentId", "אי אפשר להעביר קטגוריה לתוך עצמה או לתוך תת-קטגוריה שלה.");
            }
        }

        var level = parentId is { } p ? tree.LevelOf(p) + 1 : 1;
        var height = id is { } existing ? tree.HeightOf(existing) : 1;
        if (level + height - 1 > CategoryTree.MaxLevel)
        {
            return new("ParentId", $"עץ הקטגוריות מוגבל ל-{CategoryTree.MaxLevel} רמות.");
        }

        return tree.SlugTaken(parentId, slug, except: id) ? new("Slug", SlugTakenMessage) : null;
    }

    /// <summary>
    /// יעד קיים, מחוץ לקטגוריה שנמחקת; תתי-הקטגוריות שעוברות אליו לא חורגות מ-3 רמות, והכתובות שלהן פנויות אצלו.
    /// </summary>
    private static CategoryResult<AdminCategoryDto>.Invalid? CheckTarget(CategoryTree tree, int id, int target,
        IReadOnlyList<Category> children)
    {
        if (!tree.Contains(target))
        {
            return new("TargetCategoryId", "קטגוריית היעד לא נמצאה.");
        }

        if (tree.IsInSubtree(id, target))
        {
            return new("TargetCategoryId", "אי אפשר להעביר לקטגוריה שנמחקת או לתת-קטגוריה שלה.");
        }

        var level = tree.LevelOf(target) + 1;
        if (children.Any(c => level + tree.HeightOf(c.Id) - 1 > CategoryTree.MaxLevel))
        {
            return new("TargetCategoryId",
                $"תתי-הקטגוריות לא יכולות לעבור לשם: עץ הקטגוריות מוגבל ל-{CategoryTree.MaxLevel} רמות.");
        }

        return children.Any(c => tree.SlugTaken(target, c.Slug))
            ? new("TargetCategoryId", "באחת מתתי-הקטגוריות יש כתובת שכבר קיימת בקטגוריית היעד.")
            : null;
    }

    /// <summary>מעתיק את שדות הבקשה לקטגוריה, בלי רווחים מסביב; שדה רשות ריק נשמר כ-null.</summary>
    private static void Apply(Category category, SaveCategoryRequest request, string slug)
    {
        category.ParentId = request.ParentId;
        category.Name = request.Name!.Trim();
        category.Slug = slug;
        category.ImageUrl = Trimmed(request.ImageUrl);
        category.BannerUrl = Trimmed(request.BannerUrl);
        category.TopText = Trimmed(request.TopText);
        category.IsVisible = request.IsVisible;
        category.ShowInMenu = request.ShowInMenu;
        category.SortOrder = request.SortOrder ?? category.SortOrder;
        category.SeoTitle = Trimmed(request.SeoTitle);
        category.SeoDescription = Trimmed(request.SeoDescription);
    }

    /// <summary>הקטגוריה כפי שהיומן מציג אותה (D70): כל שדה בתווית בעברית, והאב לפי שמו.</summary>
    private static IReadOnlyList<(string Label, string? Value)> Describe(Category c, IReadOnlyList<Category> all) =>
    [
        ("שם", c.Name),
        ("כתובת", c.Slug),
        ("קטגוריית אב", c.ParentId is { } parentId ? all.FirstOrDefault(p => p.Id == parentId)?.Name : "—"),
        ("מוצגת באתר", FieldChanges.YesNo(c.IsVisible)),
        ("מוצגת בתפריט", FieldChanges.YesNo(c.ShowInMenu)),
        ("טקסט עליון", c.TopText),
        ("תמונה", c.ImageUrl),
        ("באנר", c.BannerUrl),
        ("כותרת לגוגל", c.SeoTitle),
        ("תיאור לגוגל", c.SeoDescription),
    ];

    /// <summary>העץ מהקטגוריות שבזיכרון (כולל שינויים שעוד לא נשמרו).</summary>
    private static CategoryTree TreeOf(IEnumerable<Category> all) => new(all.Select(c => (c.Id, c.ParentId, c.Slug)));

    /// <summary>Slug באותיות קטנות ובלי רווחים מסביב (D25).</summary>
    private static string NormalizeSlug(string? slug) => slug!.Trim().ToLowerInvariant();

    /// <summary>טקסט בלי רווחים מסביב, או null כשהוא ריק.</summary>
    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>RowVersion תקין, או ValidationException (400).</summary>
    private static byte[] RequireRowVersion(string? rowVersion) =>
        RowVersions.Decode(rowVersion) ??
        throw new Exceptions.ValidationException("RowVersion", "חסר RowVersion תקין. יש לטעון מחדש.");
}
