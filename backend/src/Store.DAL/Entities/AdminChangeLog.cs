namespace Store.DAL.Entities;

/// <summary>יומן שינויים כללי בממשק הניהול (R7): מי שינה מה ומתי. נשמר 90 יום, ומאפשר שחזור גרסה של מוצר.</summary>
public class AdminChangeLog
{
    public long Id { get; set; }
    public string EntityType { get; set; } = "";
    public int EntityId { get; set; }
    public string Action { get; set; } = "";
    public string? DiffJson { get; set; }
    public string ChangedBy { get; set; } = "";
    public DateTime ChangedAt { get; set; }
}
