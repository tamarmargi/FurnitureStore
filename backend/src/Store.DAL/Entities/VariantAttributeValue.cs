namespace Store.DAL.Entities;

/// <summary>הערך של מאפיין וריאציה (צבע, מידה) בווריאציה מסוימת. ערך אחד לכל מאפיין.</summary>
public class VariantAttributeValue
{
    public int VariantId { get; set; }
    public ProductVariant Variant { get; set; } = null!;
    public int AttributeId { get; set; }
    public CatalogAttribute Attribute { get; set; } = null!;
    public int OptionId { get; set; }
    public AttributeOption Option { get; set; } = null!;
}
