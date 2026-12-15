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
    /// <summary>
    /// השורה בסל שממנה נוצרה השורה בהזמנה. אחרי התשלום יורדת מהסל בדיוק השורה הזו (עם אותן בחירות), ולא שורה אחרת של
    /// אותה וריאציה. בלי מפתח זר: שורת הסל יכולה להימחק לפני כן.
    /// </summary>
    public int? CartItemId { get; set; }
    public decimal LineTotal { get; set; }
    /// <summary>
    /// כמה יחידות ירדו בפועל מהמלאי כשההזמנה שולמה (פחות מהכמות כשהמלאי לא הספיק, 0 לוריאציה בלי ספירת מלאי).
    /// בביטול או בהחזרה בדיוק הכמות הזו חוזרת למלאי.
    /// </summary>
    public int StockTaken { get; set; }
}
