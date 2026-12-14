using Microsoft.EntityFrameworkCore;

namespace Store.DAL.Seeding;

/// <summary>מריץ את המיגרציות שעוד לא הורצו על המסד.</summary>
public sealed class DatabaseMigrator(AppDbContext db)
{
    /// <summary>מעדכן את מבנה המסד לגרסה האחרונה. בטוח להרצה חוזרת.</summary>
    public Task MigrateAsync(CancellationToken ct) => db.Database.MigrateAsync(ct);
}
