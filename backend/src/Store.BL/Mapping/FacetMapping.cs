using System.Globalization;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Mapping;

/// <summary>בונה את המסננים לתצוגה מהספירות שחזרו מהמסד, בסדר שהוגדר בקטגוריה.</summary>
public static class FacetMapping
{
    public const string BrandCode = "brand";
    public const string CategoryCode = "category";

    /// <summary>
    /// מסנן החדרים בעמוד המבצעים: כל קטגוריה ראשית שיש בה מוצרים, בסדר התפריט. Value הוא הנתיב שנשלח בפרמטר
    /// category. קטגוריה מסומנת אם היא נבחרה או שנבחרה תת-קטגוריה שלה. null כשאין קטגוריה להציג.
    /// </summary>
    public static FacetDto? ToCategoryFacet(IReadOnlyList<CategoryTreeDto> roots, IReadOnlyList<CategoryCount> counts,
        string? selectedPath)
    {
        var byId = counts.ToDictionary(c => c.CategoryId, c => c.Count);
        var values = roots
            .Select(r => (Root: r, Count: byId.GetValueOrDefault(r.Id),
                Selected: selectedPath is not null
                          && (selectedPath == r.Path || selectedPath.StartsWith(r.Path + "/", StringComparison.Ordinal))))
            .Where(v => v.Count > 0 || v.Selected)
            .Select(v => new FacetValueDto(v.Root.Path, v.Root.Name, null, null, v.Count, v.Selected))
            .ToList();

        return values.Count == 0 ? null : new FacetDto(CategoryCode, "קטגוריה", "category", null, values, null, null);
    }

    /// <summary>
    /// מסנן לכל מאפיין שיש לו ערכים להציג, ובסוף מסנן מותג. ערך מוצג אם יש לו מוצרים, או אם הלקוח כבר בחר בו
    /// (כדי שיוכל לבטל אותו, גם כשאין לו תוצאות). מאפיין טקסט לא מוצג, כי לא מסננים לפיו.
    /// </summary>
    public static IReadOnlyList<FacetDto> ToFacetDtos(
        IReadOnlyList<FilterAttributeRow> attributes, ProductFacets facets, ProductFilter filter,
        IReadOnlyList<BrandRow> selectedBrands)
    {
        var optionCounts = facets.Options.ToDictionary(o => (o.AttributeId, o.OptionId), o => o.Count);
        var flagCounts = facets.Flags.ToDictionary(f => f.AttributeId, f => f.Count);
        var numberSpans = facets.Numbers.ToDictionary(n => n.AttributeId);
        var selectedOptions = filter.Options.SelectMany(o => o.OptionIds.Select(id => (o.AttributeId, id))).ToHashSet();

        var result = new List<FacetDto>();
        foreach (var attribute in attributes)
        {
            var facet = attribute.DataType switch
            {
                AttributeDataType.Option or AttributeDataType.MultiOption => OptionFacet(attribute, optionCounts, selectedOptions),
                AttributeDataType.Boolean => BooleanFacet(attribute, flagCounts, filter),
                AttributeDataType.Number => RangeFacet(attribute, numberSpans, filter),
                _ => null,
            };

            if (facet is not null)
            {
                result.Add(facet);
            }
        }

        // מותג שנבחר ואין לו תוצאות לא חוזר מהספירה, ולכן מוסיפים אותו עם 0.
        var brands = facets.Brands
            .Concat(selectedBrands
                .Where(s => facets.Brands.All(b => b.BrandId != s.Id))
                .Select(s => new BrandCount(s.Id, s.Name, 0)))
            .OrderBy(b => b.Name, StringComparer.Ordinal)
            .Select(b => new FacetValueDto(b.BrandId.ToString(CultureInfo.InvariantCulture), b.Name, null, null, b.Count,
                filter.BrandIds.Contains(b.BrandId)))
            .ToList();
        if (brands.Count > 0)
        {
            result.Add(new FacetDto(BrandCode, "מותג", "brand", null, brands, null, null));
        }

        return result;
    }

    /// <summary>מחיר נמוך וגבוה מהספירות, או null כשאין מוצר עם מחיר.</summary>
    public static PriceRangeDto? ToPriceRangeDto(PriceSpan? span) => span is null ? null : new(span.Min, span.Max);

    /// <summary>מסנן בחירה מרשימה: כל ערך עם מספר מוצרים, בסדר הערכים במאפיין.</summary>
    private static FacetDto? OptionFacet(FilterAttributeRow attribute, IReadOnlyDictionary<(int, int), int> counts,
        IReadOnlySet<(int, int)> selected)
    {
        var values = attribute.Options
            .Select(o => (Option: o, Count: counts.GetValueOrDefault((attribute.Id, o.Id)), Selected: selected.Contains((attribute.Id, o.Id))))
            .Where(v => v.Count > 0 || v.Selected)
            .Select(v => new FacetValueDto(v.Option.Id.ToString(CultureInfo.InvariantCulture), v.Option.Label,
                v.Option.HexColor, v.Option.SwatchUrl, v.Count, v.Selected))
            .ToList();

        return values.Count == 0 ? null : new FacetDto(attribute.Code, attribute.Name, "option", attribute.Unit, values, null, null);
    }

    /// <summary>מסנן כן/לא: ערך אחד, "כן", עם מספר המוצרים שמסומנים כך.</summary>
    private static FacetDto? BooleanFacet(FilterAttributeRow attribute, IReadOnlyDictionary<int, int> counts, ProductFilter filter)
    {
        var count = counts.GetValueOrDefault(attribute.Id);
        var selected = filter.Flags.Any(f => f.AttributeId == attribute.Id && f.Value);
        return count == 0 && !selected
            ? null
            : new FacetDto(attribute.Code, attribute.Name, "boolean", null,
                [new FacetValueDto("true", "כן", null, null, count, selected)], null, null);
    }

    /// <summary>
    /// מסנן טווח: הערך הנמוך והגבוה בין המוצרים, לבחירת טווח (למשל רמת קושי 3–6). אם הלקוח בחר טווח ואין לו מוצרים,
    /// המסנן נשאר עם הטווח שנבחר, כדי שאפשר יהיה לשנות או לבטל אותו.
    /// </summary>
    private static FacetDto? RangeFacet(FilterAttributeRow attribute, IReadOnlyDictionary<int, NumberSpan> spans, ProductFilter filter)
    {
        if (spans.TryGetValue(attribute.Id, out var span))
        {
            return new FacetDto(attribute.Code, attribute.Name, "range", attribute.Unit, [], span.Min, span.Max);
        }

        var selected = filter.Ranges.FirstOrDefault(r => r.AttributeId == attribute.Id);
        return selected is null
            ? null
            : new FacetDto(attribute.Code, attribute.Name, "range", attribute.Unit, [], selected.Min, selected.Max);
    }
}
