using System.Globalization;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Mapping;

/// <summary>
/// המרה של נתוני עמוד המוצר מהמסד ל-DTO (R3): מטריצת הווריאציות, אפשרויות המחיר, התוספות והמפרט,
/// מסודרים לפי שיוך המאפיינים לקטגוריה של המוצר.
/// </summary>
public static class ProductDetailsMapping
{
    /// <summary>
    /// בונה את עמוד המוצר. bindings קובעים את סדר המאפיינים ואילו מאפיינים מוצגים במפרט; מאפיין בלי שיוך
    /// לקטגוריה מוצג אחרי כל המשויכים (בווריאציות ובאפשרויות), ולא מוצג במפרט.
    /// </summary>
    public static ProductDetailsDto ToDetailsDto(this ProductDetailsRow row, IReadOnlyList<BreadcrumbDto> breadcrumbs,
        IReadOnlyList<AttributeBindingRow> bindings)
    {
        var isQuote = row.SaleType == SaleType.Quote;
        var isOnSale = row.MinSalePrice is not null;
        var order = bindings.ToDictionary(b => b.AttributeId, b => b.Order);

        // מקום המאפיין לפי השיוך לקטגוריה; מאפיין בלי שיוך בסוף.
        int OrderOf(int attributeId) => order.TryGetValue(attributeId, out var o) ? o : int.MaxValue;

        return new ProductDetailsDto(
            row.Id,
            row.Name,
            row.Slug,
            row.Sku,
            row.ShortLine,
            row.Description,
            row.CareInstructions,
            row.Brand is null ? null : new ProductBrandDto(row.Brand.Id, row.Brand.Name, row.Brand.LogoUrl),
            breadcrumbs,
            IsPriceOnRequest: isQuote,
            MinPrice: isQuote ? null : row.MinPrice,
            MaxPrice: isQuote ? null : row.MaxPrice,
            Price: isQuote ? null : row.EffectiveMinPrice,
            CompareAtPrice: isQuote ? null : row.CompareAtPrice,
            Savings: isQuote ? null : row.CompareAtPrice - row.EffectiveMinPrice,
            isOnSale && !isQuote,
            row.IsInStock,
            ProductMapping.LabelsOf(row.Labels, row.SaleType, isOnSale, row.IsInStock),
            row.Width,
            row.Depth,
            row.Height,
            row.WarrantyYears,
            row.LeadTimeMinDays,
            row.LeadTimeMaxDays,
            row.DeliveryFee,
            row.VideoUrl,
            row.SeoTitle,
            row.SeoDescription,
            row.Images.Select(i => new ProductImageDto(i.Url, i.Alt, i.IsMain, i.OptionId)).ToList(),
            VariantAttributes(row.Variants, OrderOf),
            row.Variants.Select(v => ToVariantDto(v, row, isQuote, OrderOf)).ToList(),
            PriceOptions(row.PriceOptions, isQuote, OrderOf),
            row.Addons.Select(a => new ProductAddonDto(a.Id, a.Name, isQuote ? null : a.PriceDelta)).ToList(),
            Specs(row.InfoValues, bindings.Where(b => b.ShowInSpecs).Select(b => b.AttributeId).ToHashSet(), OrderOf),
            [],
            []);
    }

    /// <summary>
    /// מאפייני הווריאציה, כל אחד עם הערכים שמופיעים בווריאציות. ערך זמין אם יש לפחות וריאציה אחת שאפשר לקנות
    /// עם הערך הזה (D23); אחרת הוא מוצג באפור ואי אפשר לבחור בו (F07).
    /// </summary>
    private static List<VariantAttributeDto> VariantAttributes(IReadOnlyList<ProductVariantRow> variants, Func<int, int> orderOf)
    {
        var available = variants
            .Where(v => v.IsPurchasable)
            .SelectMany(v => v.Values)
            .Select(v => v.OptionId)
            .ToHashSet();

        return variants
            .SelectMany(v => v.Values)
            .GroupBy(v => v.AttributeId)
            .OrderBy(g => orderOf(g.Key))
            .ThenBy(g => g.Key)
            .Select(g => new VariantAttributeDto(
                g.Key,
                g.First().AttributeCode,
                g.First().AttributeName,
                g.DistinctBy(v => v.OptionId)
                    .OrderBy(v => v.OptionSortOrder)
                    .ThenBy(v => v.OptionId)
                    .Select(v => new VariantOptionDto(v.OptionId, v.Label, v.HexColor, v.SwatchUrl, available.Contains(v.OptionId)))
                    .ToList()))
            .ToList();
    }

    /// <summary>
    /// וריאציה במטריצה. זמן האספקה של הווריאציה כשהוגדר לה, אחרת של המוצר.
    /// חיסכון מוצג רק כשמחיר המבצע נמוך מהמחיר הרגיל.
    /// </summary>
    private static ProductVariantDto ToVariantDto(ProductVariantRow v, ProductDetailsRow product, bool isQuote,
        Func<int, int> orderOf)
    {
        var price = ProductVariant.EffectivePriceOf(v.Price, v.SalePrice);
        var savings = ProductVariant.IsOnSaleAt(v.Price, v.SalePrice) ? v.Price - price : (decimal?)null;
        var hasOwnLeadTime = v.LeadTimeMinDays is not null || v.LeadTimeMaxDays is not null;

        return new ProductVariantDto(
            v.Id,
            v.Sku,
            v.Values.OrderBy(a => orderOf(a.AttributeId)).ThenBy(a => a.AttributeId).Select(a => a.OptionId).ToList(),
            RegularPrice: isQuote ? null : v.Price,
            Price: isQuote ? null : price,
            Savings: isQuote ? null : savings,
            v.IsPurchasable,
            IsMadeToOrder: v.Stock is null,
            hasOwnLeadTime ? v.LeadTimeMinDays : product.LeadTimeMinDays,
            hasOwnLeadTime ? v.LeadTimeMaxDays : product.LeadTimeMaxDays);
    }

    /// <summary>אפשרויות המחיר מקובצות לפי מאפיין, כולל אלה שלא זמינות (מוצגות באפור).</summary>
    private static List<PriceOptionGroupDto> PriceOptions(IReadOnlyList<ProductPriceOptionRow> options, bool isQuote,
        Func<int, int> orderOf)
    {
        return options
            .GroupBy(o => o.AttributeId)
            .OrderBy(g => orderOf(g.Key))
            .ThenBy(g => g.Key)
            .Select(g => new PriceOptionGroupDto(
                g.Key,
                g.First().AttributeCode,
                g.First().AttributeName,
                g.OrderBy(o => o.SortOrder)
                    .ThenBy(o => o.OptionId)
                    .Select(o => new PriceOptionDto(o.OptionId, o.Label, o.HexColor, o.SwatchUrl,
                        isQuote ? null : o.PriceDelta, o.IsAvailable))
                    .ToList()))
            .ToList();
    }

    /// <summary>
    /// שורות המפרט: רק מאפיינים שמסומנים "מוצג במפרט" בקטגוריה של המוצר. ב-MultiOption כל הערכים בשורה אחת.
    /// </summary>
    private static List<ProductSpecDto> Specs(IReadOnlyList<ProductInfoValueRow> values, IReadOnlySet<int> shownAttributeIds,
        Func<int, int> orderOf)
    {
        return values
            .Where(v => shownAttributeIds.Contains(v.AttributeId))
            .GroupBy(v => v.AttributeId)
            .OrderBy(g => orderOf(g.Key))
            .Select(g => new ProductSpecDto(g.First().AttributeCode, g.First().AttributeName, FormatValue(g.ToList())))
            .Where(s => s.Value.Length > 0)
            .ToList();
    }

    /// <summary>הערך כטקסט לתצוגה לפי סוג המאפיין: שמות הערכים, מספר עם יחידה, כן/לא, או הטקסט עצמו.</summary>
    private static string FormatValue(IReadOnlyList<ProductInfoValueRow> values)
    {
        var first = values[0];
        return first.DataType switch
        {
            AttributeDataType.Option or AttributeDataType.MultiOption => string.Join(", ", values
                .Where(v => v.OptionLabel is not null)
                .OrderBy(v => v.OptionSortOrder)
                .Select(v => v.OptionLabel)),
            AttributeDataType.Number when first.NumberValue is { } number =>
                first.Unit is null ? FormatNumber(number) : $"{FormatNumber(number)} {first.Unit}",
            AttributeDataType.Boolean when first.BoolValue is { } flag => flag ? "כן" : "לא",
            AttributeDataType.Text => first.TextValue?.Trim() ?? "",
            _ => "",
        };

        // מספר בלי אפסים מיותרים, עם נקודה עשרונית קבועה.
        static string FormatNumber(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
