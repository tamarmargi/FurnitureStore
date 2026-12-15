using Store.BL.Domain;
using Store.BL.Dtos.Categories;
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
}
