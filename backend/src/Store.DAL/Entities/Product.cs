using Store.DAL.Search;

namespace Store.DAL.Entities;

/// <summary>
/// מוצר בקטלוג. המחיר והמלאי נמצאים בווריאציות. השדות MinPrice, EffectiveMinPrice ו-IsInStock מחושבים מהן בשמירה,
/// כדי שהסינון והמיון ירוצו על אינדקס בלי לחשב אותם בכל שאילתה.
/// </summary>
public class Product : ITimestamped
{
    public int Id { get; set; }
    public string Sku { get; set; } = "";
    public string NormalizedSku { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public string? ShortLine { get; set; }
    public string? Description { get; set; }
    /// <summary>חומרים והוראות טיפול, לטאב "חומרים וטיפול" בעמוד המוצר (F09).</summary>
    public string? CareInstructions { get; set; }
    public int? BrandId { get; set; }
    public Brand? Brand { get; set; }
    public int PrimaryCategoryId { get; set; }
    public Category PrimaryCategory { get; set; } = null!;
    public SaleType SaleType { get; set; }
    public ProductStatus Status { get; set; }
    public ProductLabels Labels { get; set; }

    // מחושבים מהווריאציות (F08, D16). null במוצר "מחיר לפי הצעה" בלי מחיר.
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public decimal? MinSalePrice { get; set; }
    /// <summary>המחיר הנמוך שהלקוח משלם בפועל, מבצע אם יש. משמש לסינון ולמיון לפי מחיר (D16).</summary>
    public decimal? EffectiveMinPrice { get; set; }
    /// <summary>
    /// המחיר הרגיל של הווריאציה שקובעת את EffectiveMinPrice, כשהיא במבצע: המחיר המקורי שמוצג מחוק בכרטיס (F04, F08).
    /// null כשהווריאציה הזולה לא במבצע.
    /// </summary>
    public decimal? CompareAtPrice { get; set; }
    public bool IsInStock { get; set; }
    public int SalesCount { get; set; }

    public int? WarrantyYears { get; set; }
    public int? LeadTimeMinDays { get; set; }
    public int? LeadTimeMaxDays { get; set; }
    public int? Width { get; set; }
    public int? Depth { get; set; }
    public int? Height { get; set; }
    public decimal DeliveryFee { get; set; }
    public string? VideoUrl { get; set; }
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }

    /// <summary>
    /// השם, המק"ט ושורת התיאור אחרי נרמול (SearchTextNormalizer). עליו בנוי אינדקס ה-Full-Text של החיפוש (R2).
    /// מתעדכן ב-UpdateSearchText בכל שמירה של אחד השדות האלה.
    /// </summary>
    public string SearchText { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<ProductCategory> Categories { get; set; } = [];
    public List<ProductVariant> Variants { get; set; } = [];
    public List<ProductAttributeValue> AttributeValues { get; set; } = [];
    public List<ProductPriceOption> PriceOptions { get; set; } = [];
    public List<ProductAddon> Addons { get; set; } = [];
    public List<ProductImage> Images { get; set; } = [];
    public List<RelatedProduct> RelatedProducts { get; set; } = [];

    /// <summary>מעדכן את טקסט החיפוש מהשם, המק"ט ושורת התיאור. נקרא בכל שמירה שמשנה אחד מהם (T-42).</summary>
    public void UpdateSearchText() =>
        SearchText = SearchTextNormalizer.Normalize($"{Name} {Sku} {ShortLine}");

    /// <summary>
    /// מחשב מחדש את השדות שנגזרים מהווריאציות (טווח מחיר, מחיר אפקטיבי, זמינות). נקרא אחרי כל שינוי בווריאציות,
    /// כולל ירידת מלאי לאפס.
    /// המחירים מחושבים רק מווריאציות שאפשר לקנות (D23), כדי ש"החל מ" יציג מחיר שהלקוח באמת ימצא.
    /// אם אף וריאציה לא זמינה, מחושבים מכל הווריאציות, כדי שהמוצר עדיין יציג מחיר.
    /// במוצר "מחיר לפי הצעה" אין מחירים באתר, ולכן כל שדות המחיר null.
    /// מבצע נחשב רק כשמחיר המבצע נמוך מהמחיר הרגיל. המחיר המקורי בכרטיס הוא של הווריאציה הזולה בפועל, ואם יש כמה
    /// כאלה, של זו עם המחיר הרגיל הגבוה (החיסכון הגדול).
    /// </summary>
    public void RecalculateFromVariants()
    {
        var purchasable = Variants.Where(v => v.IsPurchasable).ToList();
        IsInStock = purchasable.Count > 0;

        var priced = SaleType != SaleType.Purchase ? []
            : purchasable.Count > 0 ? purchasable
            : Variants;

        MinPrice = priced.Count > 0 ? priced.Min(v => v.Price) : null;
        MaxPrice = priced.Count > 0 ? priced.Max(v => v.Price) : null;
        MinSalePrice = priced.Where(v => ProductVariant.IsOnSaleAt(v.Price, v.SalePrice)).Select(v => v.SalePrice).Min();
        EffectiveMinPrice = priced.Count > 0 ? priced.Min(v => v.EffectivePrice) : null;

        var cheapest = priced.Where(v => v.EffectivePrice == EffectiveMinPrice).MaxBy(v => v.Price);
        CompareAtPrice = cheapest is not null && ProductVariant.IsOnSaleAt(cheapest.Price, cheapest.SalePrice)
            ? cheapest.Price
            : null;
    }
}
