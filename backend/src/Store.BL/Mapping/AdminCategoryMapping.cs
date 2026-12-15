using Store.BL.Domain;
using Store.BL.Dtos.Categories;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Mapping;

/// <summary>המרה מקטגוריות ל-DTOs של ממשק הניהול.</summary>
public static class AdminCategoryMapping
{
    /// <summary>העץ המלא מהשורות, לפי SortOrder ואז Id בכל רמה.</summary>
    public static IReadOnlyList<AdminCategoryNodeDto> ToTree(IReadOnlyList<AdminCategoryRow> rows)
    {
        var tree = new CategoryTree(rows.Select(r => (r.Id, r.ParentId, r.Slug)));
        var childrenOf = rows.ToLookup(r => r.ParentId);

        AdminCategoryNodeDto Build(AdminCategoryRow r) => new(
            r.Id, r.ParentId, r.Name, r.Slug, tree.PathOf(r.Id), tree.LevelOf(r.Id), r.ImageUrl, r.IsVisible, r.ShowInMenu,
            r.SortOrder, r.ProductCount, RowVersions.Encode(r.RowVersion),
            childrenOf[r.Id].OrderBy(c => c.SortOrder).ThenBy(c => c.Id).Select(Build).ToList());

        return childrenOf[null].OrderBy(c => c.SortOrder).ThenBy(c => c.Id).Select(Build).ToList();
    }

    /// <summary>קטגוריה לעריכה. path = הכתובת שלה בעץ.</summary>
    public static AdminCategoryDto ToDetails(Category c, string path) => new(
        c.Id, c.ParentId, c.Name, c.Slug, path, c.ImageUrl, c.BannerUrl, c.TopText, c.IsVisible, c.ShowInMenu, c.SortOrder,
        c.SeoTitle, c.SeoDescription, c.UpdatedAt, RowVersions.Encode(c.RowVersion));
}
