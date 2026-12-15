namespace Store.BL.Dtos.Attributes;

/// <summary>
/// מאפיין ברשימת ספריית המאפיינים. DataType = Option, MultiOption, Number, Boolean או Text. ProductCount = מוצרים
/// שמשתמשים בו; כשהוא גדול מ-0 אי אפשר למחוק אותו (רק להסתיר) ואי אפשר לשנות את הסוג (D37).
/// </summary>
public sealed record AdminAttributeListItemDto(
    int Id,
    string Code,
    string Name,
    string DataType,
    string? Unit,
    bool IsActive,
    int OptionCount,
    int CategoryCount,
    int ProductCount,
    string RowVersion);

/// <summary>
/// מאפיין לעריכה, עם הערכים לפי הסדר והקטגוריות שהוא משויך אליהן. TypeLocked = יש מוצרים שמשתמשים בו, ולכן הסוג
/// נעול (חוץ ממעבר מבחירה אחת לכמה ערכים).
/// </summary>
public sealed record AdminAttributeDto(
    int Id,
    string Code,
    string Name,
    string DataType,
    string? Unit,
    bool IsActive,
    int ProductCount,
    bool TypeLocked,
    IReadOnlyList<AdminAttributeOptionDto> Options,
    IReadOnlyList<AttributeCategoryDto> Categories,
    string RowVersion);

/// <summary>ערך של מאפיין. HexColor = עיגול צבע, SwatchUrl = תמונה של החומר. ProductCount = מוצרים שמשתמשים בו.</summary>
public sealed record AdminAttributeOptionDto(
    int Id,
    string Label,
    string? HexColor,
    string? SwatchUrl,
    bool IsActive,
    int ProductCount);

/// <summary>קטגוריה שהמאפיין משויך אליה.</summary>
public sealed record AttributeCategoryDto(int Id, string Name);

/// <summary>
/// יצירה או עדכון של מאפיין, כולל כל הערכים לפי הסדר. Code = רשות, רק ביצירה (בלי ערך השרת קובע קוד). ערך קיים
/// נשלח עם ה-Id שלו; ערך בלי Id נוצר; ערך קיים שלא נשלח נמחק (רק אם אף מוצר לא משתמש בו). IsActive = null: פעיל
/// ביצירה, בלי שינוי בעדכון. RowVersion חובה בעדכון.
/// </summary>
public sealed record SaveAttributeRequest(
    string? Name,
    string? Code,
    string? DataType,
    string? Unit,
    bool? IsActive,
    IReadOnlyList<SaveAttributeOptionRequest>? Options,
    string? RowVersion);

/// <summary>ערך בבקשת שמירה. עיגול צבע או תמונה, לא שניהם. IsActive = null: פעיל בערך חדש, בלי שינוי בערך קיים.</summary>
public sealed record SaveAttributeOptionRequest(int? Id, string? Label, string? HexColor, string? SwatchUrl, bool? IsActive);

/// <summary>
/// המאפיינים של קטגוריה (לשונית "מאפיינים"): Inherited = מקטגוריות האב (לקריאה בלבד, משנים אותם באב), Own = של
/// הקטגוריה עצמה לפי הסדר. RowVersion = של הקטגוריה.
/// </summary>
public sealed record CategoryAttributesDto(
    int CategoryId,
    IReadOnlyList<CategoryBindingDto> Inherited,
    IReadOnlyList<CategoryBindingDto> Own,
    string RowVersion);

/// <summary>
/// שיוך מאפיין לקטגוריה. Usage = Info (רק מידע), Variant (וריאציה עם מק"ט, מחיר ומלאי) או PriceOption (תוספת למחיר,
/// D17). FromCategoryId/Name = הקטגוריה שהשיוך מוגדר בה (באב, כשהוא עובר בירושה).
/// </summary>
public sealed record CategoryBindingDto(
    int AttributeId,
    string Code,
    string Name,
    string DataType,
    string? Unit,
    bool AttributeIsActive,
    bool IsRequired,
    bool IsFilter,
    string Usage,
    bool ShowInSpecs,
    int FromCategoryId,
    string FromCategoryName);

/// <summary>שמירת כל המאפיינים של הקטגוריה בבת אחת, לפי הסדר. RowVersion = של הקטגוריה.</summary>
public sealed record UpdateCategoryAttributesRequest(IReadOnlyList<CategoryBindingRequest>? Bindings, string? RowVersion);

/// <summary>שיוך אחד בבקשה.</summary>
public sealed record CategoryBindingRequest(int AttributeId, bool IsRequired, bool IsFilter, string? Usage, bool ShowInSpecs);

/// <summary>
/// השדות של טופס המוצר לפי הקטגוריות שלו (D37): המאפיינים (כולל מוסתרים, מסומנים), עם ההגדרות מהקטגוריה הקרובה ביותר. כשמוצר בכמה
/// קטגוריות, הראשונה (הקטגוריה הראשית) קובעת, והאחרות מוסיפות מאפיינים שחסרים.
/// </summary>
public sealed record ProductFormDto(IReadOnlyList<ProductFormAttributeDto> Attributes);

/// <summary>
/// שדה בטופס המוצר. IsActive = false: מאפיין מוסתר, שמוצג רק במוצר שכבר יש לו ערך, כדי שהשמירה לא תמחק את הערך (D37).
/// Options = הערכים לפי הסדר, כולל מוסתרים (IsActive=false), מאותה סיבה.
/// </summary>
public sealed record ProductFormAttributeDto(
    int AttributeId,
    string Code,
    string Name,
    string DataType,
    string? Unit,
    bool IsActive,
    bool IsRequired,
    bool IsFilter,
    string Usage,
    bool ShowInSpecs,
    int FromCategoryId,
    string FromCategoryName,
    IReadOnlyList<ProductFormOptionDto> Options);

/// <summary>ערך לבחירה בטופס המוצר.</summary>
public sealed record ProductFormOptionDto(int Id, string Label, string? HexColor, string? SwatchUrl, bool IsActive);
