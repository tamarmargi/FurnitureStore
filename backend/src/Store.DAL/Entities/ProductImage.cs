namespace Store.DAL.Entities;

/// <summary>תמונה בגלריה (F06). OptionId מקשר את התמונה לצבע, כדי להחליף תמונה לפי הצבע שנבחר.</summary>
public class ProductImage
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Url { get; set; } = "";
    public string? Alt { get; set; }
    public int SortOrder { get; set; }
    public bool IsMain { get; set; }
    public int? OptionId { get; set; }
    public AttributeOption? Option { get; set; }
}
