namespace Store.DAL.Entities;

/// <summary>רשומת Audit לכל שינוי סטטוס בהזמנה (R7). נכתבת באותה טרנזקציה של השינוי.</summary>
public class OrderStatusHistory
{
    public long Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public OrderStatus? PreviousStatus { get; set; }
    public OrderStatus NewStatus { get; set; }
    public DateTime ChangedAt { get; set; }
    /// <summary>שם המשתמש, או "system:nedarim-callback" כשהשינוי הגיע מהמערכת.</summary>
    public string ChangedBy { get; set; } = "";
    public string? Note { get; set; }
}
