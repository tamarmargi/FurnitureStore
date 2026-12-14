namespace Store.DAL.Entities;

/// <summary>מותג או יצרן, לסינון בקטגוריה (F03).</summary>
public class Brand
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? LogoUrl { get; set; }
}
