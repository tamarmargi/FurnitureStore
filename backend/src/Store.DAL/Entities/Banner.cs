namespace Store.DAL.Entities;

/// <summary>באנר מתחלף בדף הבית (F28), עם תמונה למחשב ולמובייל ותאריכי הצגה.</summary>
public class Banner : ITimestamped
{
    public int Id { get; set; }
    public string? Title { get; set; }
    public string? Text { get; set; }
    public string? ButtonText { get; set; }
    public string? LinkUrl { get; set; }
    public string DesktopImageUrl { get; set; } = "";
    public string MobileImageUrl { get; set; } = "";
    public DateTime? StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
