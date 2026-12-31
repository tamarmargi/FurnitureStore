namespace Store.BL.Dtos.Catalog;

/// <summary>
/// עמוד מוצר (R3, F06–F09). המחירים ברמת המוצר הם כמו בכרטיס: MinPrice–MaxPrice טווח רגיל, Price המחיר הנמוך בפועל,
/// ו-CompareAtPrice/Savings המחיר המקורי והחיסכון שלו, עד שהלקוח בוחר וריאציה.
/// מטריצת הווריאציות המלאה בתשובה, כדי שבחירת צבע או מידה בדפדפן לא תצטרך קריאה נוספת לשרת.
/// במוצר "מחיר לפי הצעה" כל המחירים, כולל של אפשרויות ותוספות, null.
/// </summary>
public sealed record ProductDetailsDto(
    int Id,
    string Name,
    string Slug,
    string Sku,
    string? ShortLine,
    string? Description,
    string? CareInstructions,
    ProductBrandDto? Brand,
    IReadOnlyList<BreadcrumbDto> Breadcrumbs,
    bool IsPriceOnRequest,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? Price,
    decimal? CompareAtPrice,
    decimal? Savings,
    bool IsOnSale,
    bool IsInStock,
    IReadOnlyList<string> Labels,
    int? Width,
    int? Depth,
    int? Height,
    int? WarrantyYears,
    int? LeadTimeMinDays,
    int? LeadTimeMaxDays,
    decimal DeliveryFee,
    string? VideoUrl,
    string? SeoTitle,
    string? SeoDescription,
    IReadOnlyList<ProductImageDto> Images,
    IReadOnlyList<VariantAttributeDto> VariantAttributes,
    IReadOnlyList<ProductVariantDto> Variants,
    IReadOnlyList<PriceOptionGroupDto> PriceOptions,
    IReadOnlyList<ProductAddonDto> Addons,
    IReadOnlyList<ProductSpecDto> Specs,
    IReadOnlyList<ProductCardDto> SimilarProducts,
    IReadOnlyList<ProductCardDto> CompleteTheRoom);

/// <summary>מותג המוצר.</summary>
public sealed record ProductBrandDto(int Id, string Name, string? LogoUrl);

/// <summary>קטגוריה בפירורי הלחם, מהשורש אל הקטגוריה של המוצר. Path לקישור לעמוד הקטגוריה.</summary>
public sealed record BreadcrumbDto(int Id, string Name, string Path);

/// <summary>תמונה בגלריה. OptionId = הצבע שהתמונה שייכת אליו, להחלפת תמונה לפי הצבע שנבחר (F06).</summary>
public sealed record ProductImageDto(string Url, string? Alt, bool IsMain, int? OptionId);

/// <summary>מאפיין וריאציה (צבע, מידה) עם הערכים שיש למוצר. ערך שאזל בכל הווריאציות מסומן IsAvailable=false (F07).</summary>
public sealed record VariantAttributeDto(int Id, string Code, string Name, IReadOnlyList<VariantOptionDto> Options);

/// <summary>ערך לבחירה במאפיין וריאציה, עם עיגול צבע או תמונת חומר.</summary>
public sealed record VariantOptionDto(int Id, string Label, string? HexColor, string? SwatchUrl, bool IsAvailable);

/// <summary>
/// וריאציה אחת במטריצה. OptionIds = הערך שלה בכל מאפיין וריאציה. RegularPrice הוא המחיר הרגיל, Price מה שמשלמים
/// (מחיר מבצע אם יש), ו-Savings ההפרש כשיש מבצע (F08). IsMadeToOrder = ייצור לפי הזמנה, בלי מלאי.
/// </summary>
public sealed record ProductVariantDto(
    int Id,
    string Sku,
    IReadOnlyList<int> OptionIds,
    decimal? RegularPrice,
    decimal? Price,
    decimal? Savings,
    bool IsAvailable,
    bool IsMadeToOrder,
    int? LeadTimeMinDays,
    int? LeadTimeMaxDays);

/// <summary>מאפיין עם תוספת מחיר (D17), למשל ידיות או רגליים, עם הערכים שאפשר לבחור.</summary>
public sealed record PriceOptionGroupDto(int AttributeId, string Code, string Name, IReadOnlyList<PriceOptionDto> Options);

/// <summary>ערך באפשרות מחיר. PriceDelta = התוספת למחיר (0 = בלי תוספת).</summary>
public sealed record PriceOptionDto(int Id, string Label, string? HexColor, string? SwatchUrl, decimal? PriceDelta, bool IsAvailable);

/// <summary>תוספת בתיבת סימון, למשל פינוי רהיט ישן (F07).</summary>
public sealed record ProductAddonDto(int Id, string Name, decimal? PriceDelta);

/// <summary>שורה בטאב "מפרט ומידות" (F09): שם המאפיין והערך שלו כטקסט לתצוגה, כולל יחידה.</summary>
public sealed record ProductSpecDto(string Code, string Name, string Value);
