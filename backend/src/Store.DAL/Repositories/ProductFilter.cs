namespace Store.DAL.Repositories;

/// <summary>סדר המוצרים ברשימה (R1). Recommended = במלאי קודם, אחר כך הכי נמכרים, אחר כך החדשים (D24).</summary>
/// <summary>Relevance = הכי מתאים לחיפוש (T-22): רק כשיש טקסט חיפוש, אחרת כמו Recommended.</summary>
public enum ProductSort { Recommended, BestSelling, Price, Newest, Relevance }

/// <summary>סינון לפי ערכים מרשימה של מאפיין אחד (צבע, מידה, חומר): מספיק שהמוצר מתאים לאחד מהם.</summary>
public sealed record OptionFilter(int AttributeId, IReadOnlyCollection<int> OptionIds);

/// <summary>סינון לפי מאפיין כן/לא, למשל "נפתחת למיטה".</summary>
public sealed record BoolFilter(int AttributeId, bool Value);

/// <summary>סינון לפי טווח של מאפיין מספרי, למשל רמת קושי 3 עד 6. גבול חסר = בלי הגבלה מאותו צד.</summary>
public sealed record RangeFilter(int AttributeId, decimal? Min, decimal? Max);

/// <summary>
/// כל תנאי הסינון, המיון והדפדוף של רשימת מוצרים באתר. הכול מתורגם לשאילתה אחת במסד (R1).
/// בין מאפיינים שונים: וגם. בתוך אותו מאפיין: או.
/// </summary>
public sealed record ProductFilter
{
    /// <summary>הקטגוריות שמוצגות באתר (הן וכל האבות שלהן). מוצר מופיע רק אם הוא משויך לאחת מהן.</summary>
    public required IReadOnlyCollection<int> VisibleCategoryIds { get; init; }

    /// <summary>הקטגוריה שנבחרה וכל תתי-הקטגוריות שלה. null = כל הקטגוריות.</summary>
    public IReadOnlyCollection<int>? CategoryIds { get; init; }

    /// <summary>טקסט חיפוש כפי שהלקוח הקליד (R2): שם דגם, מק"ט או שורת תיאור. null או ריק = בלי חיפוש.</summary>
    public string? Search { get; init; }

    public decimal? PriceMin { get; init; }
    public decimal? PriceMax { get; init; }
    public IReadOnlyCollection<int> BrandIds { get; init; } = [];
    public IReadOnlyList<OptionFilter> Options { get; init; } = [];
    public IReadOnlyList<BoolFilter> Flags { get; init; } = [];
    public IReadOnlyList<RangeFilter> Ranges { get; init; } = [];
    public bool InStockOnly { get; init; }
    public bool OnSaleOnly { get; init; }

    /// <summary>רק מוצרים שהמנהלת סימנה בתווית הזו (למשל "מבצע השבוע"). null = בלי סינון לפי תווית.</summary>
    public Entities.ProductLabels? WithLabel { get; init; }

    /// <summary>מוצרים שלא להחזיר, כי כבר הוצגו (השלמה של "מבצעי השבוע").</summary>
    public IReadOnlyCollection<int> ExcludeIds { get; init; } = [];

    /// <summary>רק המוצרים האלה (המוצרים הקשורים שנבחרו בניהול, F12). null = בלי הגבלה.</summary>
    public IReadOnlyCollection<int>? OnlyIds { get; init; }

    public ProductSort Sort { get; init; } = ProductSort.Recommended;

    /// <summary>כיוון המיון. null = ברירת המחדל של כל מיון (מחיר עולה, השאר יורד).</summary>
    public bool? Descending { get; init; }

    public int Skip { get; init; }
    public int Take { get; init; } = 16;
}

/// <summary>מוצר קשור שנבחר בניהול: המזהה שלו וסוג הקשר (דומה או משלים, F12).</summary>
public sealed record RelatedLinkRow(int ProductId, Entities.RelatedProductType Type);

/// <summary>דוגמת צבע או בד בכרטיס המוצר.</summary>
public sealed record SwatchRow(int OptionId, string Label, string? HexColor, string? SwatchUrl);

/// <summary>הצעה בהשלמה האוטומטית של החיפוש (F02): מוצר עם תמונה ומחיר.</summary>
public sealed record SuggestionRow(int Id, string Name, string Slug, string? ImageUrl, Entities.SaleType SaleType, decimal? Price);

/// <summary>שורה לכרטיס מוצר ברשימה: רק השדות שהכרטיס מציג, ישירות מהמסד (Projection).</summary>
public sealed record ProductCardRow(
    int Id,
    string Name,
    string Slug,
    Entities.SaleType SaleType,
    Entities.ProductLabels Labels,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? EffectiveMinPrice,
    decimal? CompareAtPrice,
    decimal? MinSalePrice,
    bool IsInStock,
    string? ImageUrl,
    IReadOnlyList<SwatchRow> Swatches);
