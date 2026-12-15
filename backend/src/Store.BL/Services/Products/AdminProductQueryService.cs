using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Products;

/// <summary>קריאת המוצרים בממשק הניהול (F26, R9): רשימה עם חיפוש, סינון, מיון ודפדוף בשרת.</summary>
public interface IAdminProductQueryService
{
    /// <summary>עמוד אחד של מוצרים, כולל טיוטות ומוסתרים. קלט לא תקין (או קטגוריה שלא קיימת) זורק ValidationException.</summary>
    Task<PagedResult<AdminProductListItemDto>> ListAsync(AdminProductQueryParameters query, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository. כל הסינון והדפדוף במסד.</summary>
public sealed class AdminProductQueryService(
    IAdminProductRepository products,
    IAdminCategoryRepository categories,
    IValidator<AdminProductQueryParameters> validator) : IAdminProductQueryService
{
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

    /// <summary>שורה ברשימה.</summary>
    private static AdminProductListItemDto ToListItem(AdminProductListRow r) => new(
        r.Id, r.Name, r.Sku, r.Slug, r.MainImageUrl, r.PrimaryCategoryId, r.PrimaryCategoryName, r.SaleType.ToString(),
        r.MinPrice, r.MaxPrice, r.EffectiveMinPrice, r.IsOnSale, r.IsInStock, r.TrackedStock, r.HasMadeToOrder,
        r.Status.ToString(), r.UpdatedAt, r.UpdatedBy, RowVersions.Encode(r.RowVersion));
}
