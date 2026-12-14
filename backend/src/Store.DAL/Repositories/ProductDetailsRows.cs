using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>
/// השדות שצריך כדי להחליט מה עונים על Slug: אם המוצר מוצג, ובאיזו קטגוריה. שאילתה קלה, לפני טעינת העמוד המלא.
/// </summary>
public sealed record ProductLocatorRow(int Id, string Slug, ProductStatus Status, int PrimaryCategoryId,
    IReadOnlyList<int> CategoryIds);

/// <summary>
/// כל הנתונים של עמוד מוצר אחד (R3), כפי שנשמרו במסד. נטען רק אחרי שה-BL קבע שהמוצר מוצג.
/// </summary>
public sealed record ProductDetailsRow
{
    public required int Id { get; init; }
    public required string Sku { get; init; }
    public required string Slug { get; init; }
    public required string Name { get; init; }
    public string? ShortLine { get; init; }
    public string? Description { get; init; }
    public string? CareInstructions { get; init; }
    public required SaleType SaleType { get; init; }
    public required ProductLabels Labels { get; init; }
    public ProductBrandRow? Brand { get; init; }

    public decimal? MinPrice { get; init; }
    public decimal? MaxPrice { get; init; }
    public decimal? MinSalePrice { get; init; }
    public decimal? EffectiveMinPrice { get; init; }
    public decimal? CompareAtPrice { get; init; }
    public required bool IsInStock { get; init; }

    public int? WarrantyYears { get; init; }
    public int? LeadTimeMinDays { get; init; }
    public int? LeadTimeMaxDays { get; init; }
    public int? Width { get; init; }
    public int? Depth { get; init; }
    public int? Height { get; init; }
    public required decimal DeliveryFee { get; init; }
    public string? VideoUrl { get; init; }
    public string? SeoTitle { get; init; }
    public string? SeoDescription { get; init; }

    /// <summary>התמונה הראשית קודם, ואחריה לפי הסדר שנקבע.</summary>
    public required IReadOnlyList<ProductImageRow> Images { get; init; }

    /// <summary>כל הווריאציות, גם אלה שאזלו (מוצגות באפור, F07), לפי הסדר שנקבע.</summary>
    public required IReadOnlyList<ProductVariantRow> Variants { get; init; }

    public required IReadOnlyList<ProductPriceOptionRow> PriceOptions { get; init; }

    /// <summary>תוספות פעילות בלבד, לפי הסדר שנקבע.</summary>
    public required IReadOnlyList<ProductAddonRow> Addons { get; init; }

    /// <summary>ערכי המאפיינים הקבועים של המוצר (Info), למפרט.</summary>
    public required IReadOnlyList<ProductInfoValueRow> InfoValues { get; init; }
}

/// <summary>מותג המוצר, עם הלוגו.</summary>
public sealed record ProductBrandRow(int Id, string Name, string? LogoUrl);

/// <summary>תמונה בגלריה. OptionId = הצבע שהתמונה שייכת אליו (F06).</summary>
public sealed record ProductImageRow(string Url, string? Alt, bool IsMain, int? OptionId);

/// <summary>וריאציה עם המחיר, המלאי וערכי מאפייני הווריאציה שלה.</summary>
public sealed record ProductVariantRow(
    int Id,
    string Sku,
    decimal Price,
    decimal? SalePrice,
    int? Stock,
    bool IsAvailable,
    int? LeadTimeMinDays,
    int? LeadTimeMaxDays,
    IReadOnlyList<VariantValueRow> Values)
{
    /// <summary>אפשר לקנות את הווריאציה עכשיו (D23), לפי הכלל של ProductVariant. מחושב פעם אחת ביצירת השורה.</summary>
    public bool IsPurchasable { get; } = ProductVariant.CanPurchase(IsAvailable, Stock);
}

/// <summary>ערך של מאפיין וריאציה (צבע, מידה) בווריאציה, עם פרטי הערך לתצוגה.</summary>
public sealed record VariantValueRow(
    int AttributeId,
    string AttributeCode,
    string AttributeName,
    int OptionId,
    string Label,
    string? HexColor,
    string? SwatchUrl,
    int OptionSortOrder);

/// <summary>אפשרות מחיר של המוצר (D17), עם פרטי המאפיין והערך.</summary>
public sealed record ProductPriceOptionRow(
    int AttributeId,
    string AttributeCode,
    string AttributeName,
    int OptionId,
    string Label,
    string? HexColor,
    string? SwatchUrl,
    decimal PriceDelta,
    bool IsAvailable,
    int SortOrder);

/// <summary>תוספת בתיבת סימון (F07).</summary>
public sealed record ProductAddonRow(int Id, string Name, decimal PriceDelta);

/// <summary>ערך מאפיין קבוע של המוצר. רק אחד מהשדות Option/Number/Bool/Text מלא, לפי הסוג.</summary>
public sealed record ProductInfoValueRow(
    int AttributeId,
    string AttributeCode,
    string AttributeName,
    AttributeDataType DataType,
    string? Unit,
    string? OptionLabel,
    int? OptionSortOrder,
    decimal? NumberValue,
    bool? BoolValue,
    string? TextValue);

/// <summary>
/// איך מאפיין משויך לקטגוריה של המוצר: השיוך הקרוב ביותר בשרשרת הקטגוריות. Order הוא מקום המאפיין בעמוד:
/// מאפייני קטגוריות האב קודם, ובתוך כל קטגוריה לפי הסדר שנקבע בה.
/// </summary>
public sealed record AttributeBindingRow(int AttributeId, AttributeUsage Usage, bool ShowInSpecs, int Order);
