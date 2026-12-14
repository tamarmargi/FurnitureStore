namespace Store.DAL.Entities;

/// <summary>שורה בסל: וריאציה, כמות, התוספות ואפשרויות המחיר שנבחרו. הרשימות נשמרות כ-JSON בעמודה אחת.</summary>
public class CartItem
{
    public int Id { get; set; }
    public int CartId { get; set; }
    public Cart Cart { get; set; } = null!;
    public int VariantId { get; set; }
    public ProductVariant Variant { get; set; } = null!;
    public int Quantity { get; set; }
    public List<int> AddonIds { get; set; } = [];
    public List<int> PriceOptionIds { get; set; } = [];
    public DateTime CreatedAt { get; set; }
}
