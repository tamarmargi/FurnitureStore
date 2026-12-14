namespace Store.DAL.Entities;

/// <summary>
/// וריאציה של מוצר, עם מק"ט, מחיר ומלאי משלה. למוצר בלי מאפייני וריאציה יש וריאציה אחת.
/// Stock = null פירושו ייצור לפי הזמנה, בלי מעקב מלאי.
/// </summary>
public class ProductVariant : ITimestamped
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Sku { get; set; } = "";
    public string NormalizedSku { get; set; } = "";
    public decimal Price { get; set; }
    public decimal? SalePrice { get; set; }
    public int? Stock { get; set; }
    /// <summary>false = "אזל מהמלאי", או שהמנהלת סימנה "לא זמינה". מוצגת באפור ואי אפשר לבחור בה (F07).</summary>
    public bool IsAvailable { get; set; } = true;
    /// <summary>זמן אספקה של הווריאציה, כשהוא שונה מזה של המוצר.</summary>
    public int? LeadTimeMinDays { get; set; }
    public int? LeadTimeMaxDays { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<VariantAttributeValue> AttributeValues { get; set; } = [];
}
