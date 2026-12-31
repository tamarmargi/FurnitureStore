namespace Store.BL.Dtos.Catalog;

/// <summary>
/// ערך אחד במסנן, עם מספר המוצרים שיחזרו אם הלקוח יבחר בו (F03). Value הוא מה ששולחים בחזרה בפרמטר:
/// מזהה הערך (attr=color:12), "true" (attr=sofa_bed:true), או מזהה מותג (brand=3).
/// </summary>
public sealed record FacetValueDto(string Value, string Label, string? HexColor, string? SwatchUrl, int Count, bool Selected);

/// <summary>
/// מסנן אחד בצד עמוד הקטגוריה. Type: option (בחירה מרשימה), boolean (כן/לא), range (טווח מספרי, Min/Max), brand,
/// category (קטגוריות ראשיות בעמוד המבצעים; Value הוא הנתיב לפרמטר category).
/// Code הוא מה שנכתב לפני הנקודתיים בפרמטר attr.
/// </summary>
public sealed record FacetDto(
    string Code,
    string Name,
    string Type,
    string? Unit,
    IReadOnlyList<FacetValueDto> Values,
    decimal? Min,
    decimal? Max);

/// <summary>המחיר הנמוך והגבוה בתוצאות (בלי מסנן המחיר עצמו), לסליידר המחיר.</summary>
public sealed record PriceRangeDto(decimal Min, decimal Max);

/// <summary>
/// תשובת רשימת המוצרים: העמוד, הספירה, ובעמוד הראשון בלבד גם המסננים וטווח המחיר.
/// בעמודים הבאים ("טען עוד") Facets ו-PriceRange הם null, כי הם לא משתנים בין עמודים. CorrectedQuery = החיפוש אחרי
/// תיקון שגיאת כתיב, כשהחיפוש כפי שהוקלד לא מצא כלום והתוצאות הן של החיפוש המתוקן (F02); אחרת null.
/// </summary>
public sealed record ProductListDto(
    IReadOnlyList<ProductCardDto> Items,
    int Page,
    int PageSize,
    int Total,
    bool HasMore,
    IReadOnlyList<FacetDto>? Facets,
    PriceRangeDto? PriceRange,
    string? CorrectedQuery = null);
