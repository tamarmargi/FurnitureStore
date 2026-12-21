using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>מימוש השליפות על קטגוריות מול AppDbContext.</summary>
public sealed class CategoryRepository(AppDbContext db) : ICategoryRepository
{
    /// <summary>שורה לכל קטגוריה מוצגת, ממוינת לפי הסדר בתפריט.</summary>
    public async Task<IReadOnlyList<CategoryRow>> GetVisibleAsync(CancellationToken ct)
    {
        return await db.Categories
            .AsNoTracking()
            .Where(c => c.IsVisible)
            .OrderBy(c => c.ParentId)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new CategoryRow(c.Id, c.ParentId, c.Name, c.Slug, c.ImageUrl, c.SortOrder, c.ShowInMenu, c.BannerUrl, c.TopText,
                c.SeoTitle, c.SeoDescription))
            .ToListAsync(ct);
    }

    /// <summary>
    /// GROUP BY אחד במסד: לכל קטגוריה, המינימום של EffectiveMinPrice מהמוצרים שמשויכים אליה.
    /// משתמש באינדקס הראשי של ProductCategories (CategoryId, ProductId).
    /// </summary>
    public async Task<IReadOnlyList<CategoryMinPrice>> GetDirectMinPricesAsync(CancellationToken ct)
    {
        return await db.ProductCategories
            .AsNoTracking()
            .Where(pc => pc.Product.Status == ProductStatus.Published
                         && pc.Product.SaleType == SaleType.Purchase
                         && pc.Product.EffectiveMinPrice != null)
            .GroupBy(pc => pc.CategoryId)
            .Select(g => new CategoryMinPrice(g.Key, g.Min(pc => pc.Product.EffectiveMinPrice!.Value)))
            .ToListAsync(ct);
    }
}
