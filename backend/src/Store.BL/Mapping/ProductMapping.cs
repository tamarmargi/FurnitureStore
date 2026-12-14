using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Mapping;

/// <summary>המרה מפורשת משורות המסד של מוצרים ל-DTOs שחוזרים ללקוח.</summary>
public static class ProductMapping
{
    /// <summary>שורת הצעה מהמסד ל-DTO של ההשלמה האוטומטית.</summary>
    public static ProductSuggestionDto ToSuggestionDto(this SuggestionRow row) =>
        new(row.Id, row.Name, row.Slug, row.ImageUrl, row.Price, IsPriceOnRequest: row.SaleType == SaleType.Quote);

    /// <summary>שורת כרטיס מהמסד ל-DTO, כולל רשימת התוויות שהכרטיס מציג.</summary>
    public static ProductCardDto ToCardDto(this ProductCardRow row)
    {
        var isOnSale = row.MinSalePrice is not null;
        var labels = LabelsOf(row.Labels, row.SaleType, isOnSale, row.IsInStock);

        return new ProductCardDto(
            row.Id,
            row.Name,
            row.Slug,
            row.ImageUrl,
            IsPriceOnRequest: row.SaleType == SaleType.Quote,
            row.MinPrice,
            row.MaxPrice,
            Price: row.EffectiveMinPrice,
            row.CompareAtPrice,
            Savings: row.CompareAtPrice - row.EffectiveMinPrice,
            isOnSale,
            row.IsInStock,
            labels,
            row.Swatches.Select(s => new SwatchDto(s.OptionId, s.Label, s.HexColor, s.SwatchUrl)).ToList());
    }

    /// <summary>התוויות שמוצגות על המוצר, באותו סדר בכרטיס ובעמוד המוצר: Sale, New, BestSeller, CustomMade, OutOfStock.</summary>
    internal static List<string> LabelsOf(ProductLabels labels, SaleType saleType, bool isOnSale, bool isInStock) =>
        new (bool Show, string Name)[]
            {
                (isOnSale, "Sale"),
                (labels.HasFlag(ProductLabels.New), "New"),
                (labels.HasFlag(ProductLabels.BestSeller), "BestSeller"),
                (labels.HasFlag(ProductLabels.CustomMade), "CustomMade"),
                (!isInStock && saleType == SaleType.Purchase, "OutOfStock"),
            }
            .Where(l => l.Show)
            .Select(l => l.Name)
            .ToList();
}
