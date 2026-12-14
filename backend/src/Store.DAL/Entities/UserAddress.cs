namespace Store.DAL.Entities;

/// <summary>הכתובת השמורה של לקוח רשום. אחת למשתמש, וממולאת אוטומטית בקופה (F21).</summary>
public class UserAddress
{
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string City { get; set; } = "";
    public string Street { get; set; } = "";
    public string? Floor { get; set; }
    public bool HasElevator { get; set; }
    public string? Notes { get; set; }
}
