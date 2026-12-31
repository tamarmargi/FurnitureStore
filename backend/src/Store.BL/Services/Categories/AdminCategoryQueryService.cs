using Store.BL.Domain;
using Store.BL.Dtos.Categories;
using Store.BL.Dtos.Products;
using Store.BL.Mapping;
using Store.DAL.Repositories;

namespace Store.BL.Services.Categories;

/// <summary>קריאת הקטגוריות בממשק הניהול (F27): העץ המלא וקטגוריה לעריכה. תמיד מהמסד, בלי Cache.</summary>
public interface IAdminCategoryQueryService
{
    /// <summary>העץ המלא, כולל קטגוריות מוסתרות, עם מספר המוצרים בכל קטגוריה.</summary>
    Task<IReadOnlyList<AdminCategoryNodeDto>> GetTreeAsync(CancellationToken ct);

    /// <summary>קטגוריה לעריכה, או null.</summary>
    Task<AdminCategoryDto?> GetAsync(int id, CancellationToken ct);

    /// <summary>כתובת מוצעת מהשם, שעוד לא תפוסה אצל אותו אב. excludeId = הקטגוריה שעורכים, שהכתובת שלה לא נחשבת תפוסה.</summary>
    Task<SlugSuggestionDto> SuggestSlugAsync(string? name, int? parentId, int? excludeId, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository.</summary>
public sealed class AdminCategoryQueryService(IAdminCategoryRepository categories) : IAdminCategoryQueryService
{
    /// <summary>שאילתה אחת, והעץ נבנה בזיכרון.</summary>
    public async Task<IReadOnlyList<AdminCategoryNodeDto>> GetTreeAsync(CancellationToken ct) =>
        AdminCategoryMapping.ToTree(await categories.ListAsync(ct));

    /// <summary>הקטגוריה, והכתובת שלה מתוך העץ.</summary>
    public async Task<AdminCategoryDto?> GetAsync(int id, CancellationToken ct)
    {
        var category = await categories.GetAsync(id, ct);
        if (category is null)
        {
            return null;
        }

        var tree = new CategoryTree((await categories.ListAsync(ct)).Select(r => (r.Id, r.ParentId, r.Slug)));
        return AdminCategoryMapping.ToDetails(category, tree.PathOf(id));
    }

    /// <summary>
    /// התעתיק של השם (או "category" כשלא נשאר ממנו כלום), ואם הוא תפוס אצל אותו אב הסיומת הפנויה הראשונה: -2, -3 וכן הלאה.
    /// </summary>
    public async Task<SlugSuggestionDto> SuggestSlugAsync(string? name, int? parentId, int? excludeId, CancellationToken ct)
    {
        var slug = Transliteration.ToSlug(name);
        if (slug.Length == 0)
        {
            slug = "category";
        }

        var tree = new CategoryTree((await categories.ListAsync(ct)).Select(r => (r.Id, r.ParentId, r.Slug)));
        if (!tree.SlugTaken(parentId, slug, excludeId))
        {
            return new(slug);
        }

        var n = 2;
        while (tree.SlugTaken(parentId, WithSuffix(slug, n), excludeId))
        {
            n++;
        }

        return new(WithSuffix(slug, n));
    }

    /// <summary>הכתובת עם סיומת מספר, מקוצרת כך שהכול נכנס באורך המותר.</summary>
    private static string WithSuffix(string slug, int n)
    {
        var suffix = $"-{n}";
        return slug[..Math.Min(slug.Length, CategoryTree.MaxSlugLength - suffix.Length)].TrimEnd('-') + suffix;
    }
}
