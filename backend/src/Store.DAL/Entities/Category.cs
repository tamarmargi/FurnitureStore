namespace Store.DAL.Entities;

/// <summary>קטגוריה בעץ של עד 3 רמות (F27). ה-Slug ייחודי בתוך אותה קטגוריית אב.</summary>
public class Category : ITimestamped
{
    public int Id { get; set; }
    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string? ImageUrl { get; set; }
    public string? BannerUrl { get; set; }
    public string? TopText { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool ShowInMenu { get; set; } = true;
    public int SortOrder { get; set; }
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<Category> Children { get; set; } = [];
    public List<ProductCategory> ProductCategories { get; set; } = [];
    public List<CategoryAttribute> CategoryAttributes { get; set; } = [];
}
