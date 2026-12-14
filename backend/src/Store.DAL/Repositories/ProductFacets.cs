using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>מאפיין שצריך לספור עבורו Facet, עם הסוג שקובע איך סופרים.</summary>
public sealed record FacetAttribute(int Id, AttributeDataType DataType);

/// <summary>כמה מוצרים מתאימים לערך אחד מרשימה (צבע, מידה, חומר).</summary>
public sealed record OptionCount(int AttributeId, int OptionId, int Count);

/// <summary>כמה מוצרים מסומנים "כן" במאפיין כן/לא.</summary>
public sealed record FlagCount(int AttributeId, int Count);

/// <summary>הערך הנמוך והגבוה של מאפיין מספרי בין המוצרים, לבחירת טווח (למשל רמת קושי).</summary>
public sealed record NumberSpan(int AttributeId, decimal Min, decimal Max);

/// <summary>כמה מוצרים יש לכל מותג.</summary>
public sealed record BrandCount(int BrandId, string Name, int Count);

/// <summary>כמה מוצרים שונים יש בקטגוריה ראשית אחת, כולל כל תתי-הקטגוריות שלה (מסנן החדרים בעמוד המבצעים).</summary>
public sealed record CategoryCount(int CategoryId, int Count);

/// <summary>המחיר הנמוך והגבוה בין המוצרים, לסליידר המחיר.</summary>
public sealed record PriceSpan(decimal Min, decimal Max);

/// <summary>כל ספירות הסינון של רשימת מוצרים (F03, R1). Price הוא null כשאין אף מוצר עם מחיר.</summary>
public sealed record ProductFacets(
    IReadOnlyList<OptionCount> Options,
    IReadOnlyList<FlagCount> Flags,
    IReadOnlyList<NumberSpan> Numbers,
    IReadOnlyList<BrandCount> Brands,
    PriceSpan? Price,
    IReadOnlyList<CategoryCount> RootCategories);

/// <summary>מאפיין שמוצג כמסנן בקטגוריה, עם הערכים שלו בסדר התצוגה.</summary>
public sealed record FilterAttributeRow(
    int Id,
    string Code,
    string Name,
    AttributeDataType DataType,
    string? Unit,
    int SortOrder,
    IReadOnlyList<FilterOptionRow> Options);

/// <summary>ערך של מאפיין מסנן, עם עיגול צבע או תמונת חומר אם יש.</summary>
public sealed record FilterOptionRow(int Id, string Label, string? HexColor, string? SwatchUrl, int SortOrder);
