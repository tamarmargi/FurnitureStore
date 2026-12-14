namespace Store.DAL.Entities;

/// <summary>קישור בין מוצרים: דומים או משלימים (F12, עדיין לבירור).</summary>
public class RelatedProduct
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int RelatedProductId { get; set; }
    public Product Related { get; set; } = null!;
    public RelatedProductType Type { get; set; }
    public int SortOrder { get; set; }
}
