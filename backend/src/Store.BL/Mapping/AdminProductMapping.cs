using Store.BL.Domain;
using Store.BL.Dtos.Products;
using Store.DAL.Entities;

namespace Store.BL.Mapping;

/// <summary>המרה בין מוצר (עם כל הגרף שלו) לטופס העריכה, ומהטופס לבקשת שמירה (לשכפול ולשחזור מהיומן).</summary>
public static class AdminProductMapping
{
    private static readonly ProductLabels[] AllLabels =
        [ProductLabels.New, ProductLabels.BestSeller, ProductLabels.CustomMade, ProductLabels.WeeklyDeal];

    /// <summary>המוצר לטופס. דורש את הגרף המלא (FindForEditAsync).</summary>
    public static AdminProductDto ToDto(Product p) => new(
        p.Id,
        p.Name,
        p.Sku,
        p.Slug,
        p.ShortLine,
        p.Description,
        p.CareInstructions,
        p.BrandId,
        new[] { p.PrimaryCategoryId }.Concat(p.Categories.Select(c => c.CategoryId).Where(id => id != p.PrimaryCategoryId)
            .Order()).Distinct().ToList(),
        p.PrimaryCategoryId,
        p.SaleType.ToString(),
        p.Status.ToString(),
        AllLabels.Where(l => p.Labels.HasFlag(l)).Select(l => l.ToString()).ToList(),
        p.WarrantyYears,
        p.LeadTimeMinDays,
        p.LeadTimeMaxDays,
        p.Width,
        p.Depth,
        p.Height,
        p.DeliveryFee,
        p.VideoUrl,
        p.SeoTitle,
        p.SeoDescription,
        p.Variants.OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
            .Select(v => new ProductVariantData(v.Id, v.Sku, v.Price, v.SalePrice, v.Stock, v.IsAvailable, v.LeadTimeMinDays,
                v.LeadTimeMaxDays,
                v.AttributeValues.OrderBy(a => a.AttributeId).Select(a => new VariantOptionData(a.AttributeId, a.OptionId)).ToList(),
                RowVersions.Encode(v.RowVersion)))
            .ToList(),
        p.PriceOptions.OrderBy(o => o.SortOrder).ThenBy(o => o.Id)
            .Select(o => new ProductPriceOptionData(o.AttributeId, o.OptionId, o.PriceDelta, o.IsAvailable))
            .ToList(),
        p.Addons.OrderBy(a => a.SortOrder).ThenBy(a => a.Id)
            .Select(a => new ProductAddonData(a.Id, a.Name, a.PriceDelta, a.IsActive))
            .ToList(),
        p.AttributeValues.GroupBy(v => v.AttributeId).OrderBy(g => g.Min(v => v.Id))
            .Select(g => new ProductAttributeValueData(
                g.Key,
                g.Any(v => v.OptionId is not null) ? g.OrderBy(v => v.Id).Select(v => v.OptionId!.Value).ToList() : null,
                g.First().NumberValue,
                g.First().BoolValue,
                g.First().TextValue))
            .ToList(),
        p.Images.OrderBy(i => i.SortOrder).ThenBy(i => i.Id)
            .Select(i => new ProductImageData(i.Url, i.Alt, i.IsMain, i.OptionId))
            .ToList(),
        p.RelatedProducts.OrderBy(r => r.SortOrder)
            .Select(r => new RelatedProductData(r.RelatedProductId, r.Type.ToString()))
            .ToList(),
        ProductPaths.Of(p.Slug),
        p.CreatedAt,
        p.UpdatedAt,
        p.UpdatedBy,
        RowVersions.Encode(p.RowVersion));

    /// <summary>
    /// הטופס כבקשת שמירה, בלי RowVersions: הגרסה שנשמרת ביומן לשחזור (R7), והבסיס לשכפול. המלאי נשמר לתצוגה בלבד; השחזור
    /// לא מחזיר אותו (D39).
    /// </summary>
    public static SaveProductRequest ToRequest(AdminProductDto p) => new(
        p.Name,
        p.Sku,
        p.Slug,
        p.ShortLine,
        p.Description,
        p.CareInstructions,
        p.BrandId,
        p.CategoryIds,
        p.PrimaryCategoryId,
        p.SaleType,
        p.Status,
        p.Labels,
        p.WarrantyYears,
        p.LeadTimeMinDays,
        p.LeadTimeMaxDays,
        p.Width,
        p.Depth,
        p.Height,
        p.DeliveryFee,
        p.VideoUrl,
        p.SeoTitle,
        p.SeoDescription,
        p.Variants.Select(v => v with { RowVersion = null }).ToList(),
        p.PriceOptions,
        p.Addons,
        p.Attributes,
        p.Images,
        p.Related,
        RowVersion: null);
}
