namespace Store.DAL.Entities;

/// <summary>
/// שורה בהזמנה, עם Snapshot של השם, המק"ט, האפשרויות והמחיר בזמן ההזמנה.
/// ProductId ו-VariantId מתאפסים אם המוצר נמחק, וההזמנה נשארת שלמה.
/// </summary>
public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public int? VariantId { get; set; }
    public ProductVariant? Variant { get; set; }
    public string NameSnapshot { get; set; } = "";
    public string SkuSnapshot { get; set; } = "";
    /// <summary>JSON של הצבע, המידה, אפשרויות המחיר והתוספות שנבחרו, לתצוגה בלבד.</summary>
    public string OptionsSnapshot { get; set; } = "{}";
    public decimal UnitPrice { get; set; }
    public decimal UnitDeliveryFee { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}
