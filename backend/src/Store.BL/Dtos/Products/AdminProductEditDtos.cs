namespace Store.BL.Dtos.Products;

/// <summary>
/// מוצר בטופס העריכה (T-42, F26). אותן רשימות מוחזרות ונשלחות בשמירה (SaveProductRequest). SaleType = Purchase או
/// Quote; Status = Draft, Published או Hidden; Labels = New, BestSeller, CustomMade, WeeklyDeal ("מבצע השבוע" בדף הבית, D54). SitePath = הכתובת באתר, לכפתור
/// "צפייה באתר". RowVersion ב-Base64, חובה בשמירה.
/// </summary>
public sealed record AdminProductDto(
    int Id,
    string Name,
    string Sku,
    string Slug,
    string? ShortLine,
    string? Description,
    string? CareInstructions,
    int? BrandId,
    IReadOnlyList<int> CategoryIds,
    int PrimaryCategoryId,
    string SaleType,
    string Status,
    IReadOnlyList<string> Labels,
    int? WarrantyYears,
    int? LeadTimeMinDays,
    int? LeadTimeMaxDays,
    int? Width,
    int? Depth,
    int? Height,
    decimal DeliveryFee,
    string? VideoUrl,
    string? SeoTitle,
    string? SeoDescription,
    IReadOnlyList<ProductVariantData> Variants,
    IReadOnlyList<ProductPriceOptionData> PriceOptions,
    IReadOnlyList<ProductAddonData> Addons,
    IReadOnlyList<ProductAttributeValueData> Attributes,
    IReadOnlyList<ProductImageData> Images,
    IReadOnlyList<RelatedProductData> Related,
    string SitePath,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    string? UpdatedBy,
    string RowVersion);

/// <summary>
/// יצירה או עדכון של מוצר: כל הטופס בבת אחת. רשימה שנשלחת מחליפה את הקיימת: וריאציה ותוספת קיימות נשלחות עם ה-Id
/// שלהן, בלי Id נוצרות, וכאלה שלא נשלחו נמחקות. Slug ריק: ביצירה נוצר מהשם (תעתיק), בעדכון נשאר הקיים. CategoryIds =
/// לפחות אחת; PrimaryCategoryId = אחת מהן (ברירת מחדל: הראשונה). טיוטה נשמרת גם בלי מק"ט, מחיר ותמונה; פרסום (Published
/// או Hidden) בודק את שדות החובה (D39). RowVersion חובה בעדכון.
/// </summary>
public sealed record SaveProductRequest(
    string? Name,
    string? Sku,
    string? Slug,
    string? ShortLine,
    string? Description,
    string? CareInstructions,
    int? BrandId,
    IReadOnlyList<int>? CategoryIds,
    int? PrimaryCategoryId,
    string? SaleType,
    string? Status,
    IReadOnlyList<string>? Labels,
    int? WarrantyYears,
    int? LeadTimeMinDays,
    int? LeadTimeMaxDays,
    int? Width,
    int? Depth,
    int? Height,
    decimal? DeliveryFee,
    string? VideoUrl,
    string? SeoTitle,
    string? SeoDescription,
    IReadOnlyList<ProductVariantData>? Variants,
    IReadOnlyList<ProductPriceOptionData>? PriceOptions,
    IReadOnlyList<ProductAddonData>? Addons,
    IReadOnlyList<ProductAttributeValueData>? Attributes,
    IReadOnlyList<ProductImageData>? Images,
    IReadOnlyList<RelatedProductData>? Related,
    string? RowVersion);

/// <summary>
/// וריאציה: מק"ט, מחיר, מחיר מבצע (נמוך מהמחיר), מלאי (null = ייצור לפי הזמנה), זמינות וזמן אספקה משלה. Options = ערך
/// אחד לכל מאפיין וריאציה של הקטגוריה (D17). RowVersion של וריאציה קיימת חובה: אם המלאי שלה השתנה בינתיים (הזמנה),
/// השמירה מחזירה 409 ולא דורסת את המלאי.
/// </summary>
public sealed record ProductVariantData(
    int? Id,
    string? Sku,
    decimal? Price,
    decimal? SalePrice,
    int? Stock,
    bool? IsAvailable,
    int? LeadTimeMinDays,
    int? LeadTimeMaxDays,
    IReadOnlyList<VariantOptionData>? Options,
    string? RowVersion);

/// <summary>הערך של מאפיין וריאציה אחד בווריאציה.</summary>
public sealed record VariantOptionData(int AttributeId, int OptionId);

/// <summary>אפשרות מחיר (D17): ערך של מאפיין מסוג PriceOption, עם תוספת למחיר (גם שלילית) וזמינות.</summary>
public sealed record ProductPriceOptionData(int AttributeId, int OptionId, decimal PriceDelta, bool IsAvailable);

/// <summary>תוספת בתיבת סימון (מזרן, פינוי). Id = של תוספת קיימת, null לחדשה.</summary>
public sealed record ProductAddonData(int? Id, string? Name, decimal PriceDelta, bool IsActive);

/// <summary>
/// ערך של מאפיין מידע (Info) במוצר, לפי סוג המאפיין: OptionIds (ערך אחד, או כמה ב-MultiOption), Number, Bool או Text.
/// </summary>
public sealed record ProductAttributeValueData(
    int AttributeId,
    IReadOnlyList<int>? OptionIds,
    decimal? Number,
    bool? Bool,
    string? Text);

/// <summary>
/// תמונה בגלריה לפי הסדר: קישור (https או נתיב באתר, D35), טקסט חלופי, תמונה ראשית (אחת), וערך (צבע) שהתמונה שייכת
/// לו, מתוך ערכי הווריאציות או אפשרויות המחיר של המוצר.
/// </summary>
public sealed record ProductImageData(string? Url, string? Alt, bool IsMain, int? OptionId);

/// <summary>מוצר קשור: Similar (דומים) או Complete (השלימו את החדר).</summary>
public sealed record RelatedProductData(int ProductId, string? Type);

/// <summary>
/// בקשה ל"צור את כל השילובים": המק"ט של המוצר, ולכל מאפיין וריאציה הערכים שנבחרו. עד 200 שילובים.
/// </summary>
public sealed record VariantCombinationsRequest(string? Sku, IReadOnlyList<VariantCombinationAttribute>? Attributes);

/// <summary>מאפיין וריאציה והערכים שנבחרו בו, לפי הסדר.</summary>
public sealed record VariantCombinationAttribute(int AttributeId, IReadOnlyList<int>? OptionIds);

/// <summary>
/// שילוב אחד: הערכים, ומק"ט מוצע (המק"ט של המוצר וקוד לכל ערך, למשל BR-1042-AFOR-90190, D39) שאפשר לשנות לפני השמירה.
/// </summary>
public sealed record VariantCombinationDto(string Sku, IReadOnlyList<VariantCombinationOptionDto> Options);

/// <summary>ערך בשילוב, עם השם שלו לתצוגה.</summary>
public sealed record VariantCombinationOptionDto(int AttributeId, int OptionId, string Label);

/// <summary>כתובת מוצעת למוצר לפי השם (תעתיק), שעוד לא תפוסה.</summary>
public sealed record SlugSuggestionDto(string Slug);

/// <summary>
/// רשומה ביומן השינויים של מוצר (R7). Action = Created, Updated, Duplicated, Restored או Bulk.&lt;פעולה&gt;. Changes =
/// השדות שהשתנו (ברשימות רק שם השדה). CanRestore = יש בה גרסה מלאה לשחזור.
/// </summary>
public sealed record ProductHistoryEntryDto(
    long Id,
    string Action,
    string ChangedBy,
    DateTime ChangedAt,
    IReadOnlyList<ProductChangeDto> Changes,
    bool CanRestore);

/// <summary>שדה שהשתנה. Before/After = הערך לפני ואחרי (עד 200 תווים); null ברשימות או כשלא היה ערך.</summary>
public sealed record ProductChangeDto(string Field, string? Before, string? After);

/// <summary>שחזור גרסה מהיומן: ה-RowVersion הנוכחי של המוצר, כמו בכל שמירה.</summary>
public sealed record RestoreProductRequest(string? RowVersion);
