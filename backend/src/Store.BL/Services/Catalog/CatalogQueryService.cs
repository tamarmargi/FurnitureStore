using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.DAL.Repositories;

namespace Store.BL.Services.Catalog;

/// <summary>שליפות הקטלוג הציבוריות (צד הלקוח).</summary>
public interface ICatalogQueryService
{
    /// <summary>עץ הקטגוריות המוצגות, עם "החל מ" לכל קטגוריה. מגיע מה-Cache.</summary>
    Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(CancellationToken ct);
}

/// <summary>מימוש השליפות מעל ה-Repositories, עם Cache לנתונים שנקראים בכל עמוד.</summary>
public sealed class CatalogQueryService(ICategoryRepository categories, ICatalogCache cache) : ICatalogQueryService
{
    /// <summary>מחזיר את העץ מה-Cache, וטוען אותו מהמסד רק כשאין בו.</summary>
    public Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(CancellationToken ct) =>
        cache.GetCategoryTreeAsync(LoadCategoryTreeAsync, ct);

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

        return new CategoryTreeDto(row.Id, row.Name, row.Slug, path, row.ImageUrl, row.ShowInMenu, prices.Min(), children);
    }
}
