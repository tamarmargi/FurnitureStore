namespace Store.DAL.Entities;

/// <summary>
/// ערך של מאפיין מסוג Info במוצר. רק אחד מהשדות מלא, לפי סוג המאפיין, וב-MultiOption יש שורה לכל ערך.
/// מאפייני וריאציה נשמרים ב-VariantAttributeValue, ואפשרויות מחיר ב-ProductPriceOption.
/// </summary>
public class ProductAttributeValue
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int AttributeId { get; set; }
    public CatalogAttribute Attribute { get; set; } = null!;
    public int? OptionId { get; set; }
    public AttributeOption? Option { get; set; }
    public decimal? NumberValue { get; set; }
    public bool? BoolValue { get; set; }
    public string? TextValue { get; set; }
}
