namespace Store.DAL.Entities;

/// <summary>תוספת שמסמנים בתיבת סימון ומוסיפה למחיר, למשל 2 מזרנים או פינוי רהיט ישן (F07).</summary>
public class ProductAddon
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Name { get; set; } = "";
    public decimal PriceDelta { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}
