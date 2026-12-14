namespace Store.DAL.Entities;

/// <summary>ישות עם תאריכי יצירה ועדכון ב-UTC. AppDbContext ממלא אותם אוטומטית בשמירה.</summary>
public interface ITimestamped
{
    DateTime CreatedAt { get; set; }
    DateTime UpdatedAt { get; set; }
}
