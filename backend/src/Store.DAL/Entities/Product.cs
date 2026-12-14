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

    /// <summary>
    /// מחשב מחדש את השדות שנגזרים מהווריאציות (טווח מחיר, מחיר אפקטיבי, זמינות). נקרא אחרי כל שינוי בווריאציות.
    /// במוצר "מחיר לפי הצעה" אין מחירים באתר, ולכן כל שדות המחיר null.
    /// </summary>
    public void RecalculateFromVariants()
    {
        var priced = SaleType == SaleType.Purchase ? Variants : [];

        MinPrice = priced.Count > 0 ? priced.Min(v => v.Price) : null;
        MaxPrice = priced.Count > 0 ? priced.Max(v => v.Price) : null;
        MinSalePrice = priced.Where(v => v.SalePrice is not null).Select(v => v.SalePrice).Min();
        EffectiveMinPrice = priced.Count > 0 ? priced.Min(v => v.SalePrice ?? v.Price) : null;
        IsInStock = Variants.Any(v => v.IsAvailable && v.Stock is null or > 0);
    }
}
