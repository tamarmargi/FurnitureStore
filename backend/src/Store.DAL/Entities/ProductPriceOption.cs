namespace Store.DAL.Entities;

/// <summary>אפשרות בחירה שמשנה את המחיר, בלי מק"ט ובלי מלאי (D17): ידיות, רגליים, צבע שני למדפים.</summary>
public class ProductPriceOption
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int AttributeId { get; set; }
    public CatalogAttribute Attribute { get; set; } = null!;
    public int OptionId { get; set; }
    public AttributeOption Option { get; set; } = null!;
    public decimal PriceDelta { get; set; }
    public bool IsAvailable { get; set; } = true;
    public int SortOrder { get; set; }
}
