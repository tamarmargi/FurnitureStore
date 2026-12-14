namespace Store.DAL.Entities;

/// <summary>עמוד תוכן שהמנהלת עורכת: אודות, תקנון, פרטיות, משלוחים והחזרות, הצהרת נגישות (F28).</summary>
public class ContentPage : ITimestamped
{
    public int Id { get; set; }
    public string Slug { get; set; } = "";
    public string Title { get; set; } = "";
    public string Html { get; set; } = "";
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
