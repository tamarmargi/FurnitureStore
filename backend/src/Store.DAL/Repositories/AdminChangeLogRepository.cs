using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>
/// יומן השינויים בממשק הניהול (R7): רשומה לכל שמירה, ההיסטוריה של ישות אחת, ומחיקת רשומות ישנות. ההוספה נשמרת יחד עם
/// השינוי עצמו (אותו AppDbContext), כך שאין שינוי בלי רשומה ולא רשומה בלי שינוי.
/// </summary>
public interface IAdminChangeLogRepository
{
    /// <summary>מוסיף רשומה, שנשמרת ב-SaveChanges הבא של השינוי.</summary>
    void Add(AdminChangeLog entry);

    /// <summary>הרשומות של ישות אחת מ-sinceUtc והלאה, מהחדשה לישנה, עד take.</summary>
    Task<IReadOnlyList<AdminChangeLog>> ListAsync(string entityType, int entityId, DateTime sinceUtc, int take,
        CancellationToken ct);

    /// <summary>רשומה אחת של הישות, או null.</summary>
    Task<AdminChangeLog?> GetAsync(string entityType, int entityId, long id, CancellationToken ct);

    /// <summary>מוחק את כל הרשומות שנכתבו לפני beforeUtc. מחזיר כמה נמחקו.</summary>
    Task<int> PurgeAsync(DateTime beforeUtc, CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminChangeLogRepository(AppDbContext db) : IAdminChangeLogRepository
{
    /// <summary>מסמן להוספה.</summary>
    public void Add(AdminChangeLog entry) => db.AdminChangeLogs.Add(entry);

    /// <summary>לפי האינדקס (EntityType, EntityId, ChangedAt).</summary>
    public async Task<IReadOnlyList<AdminChangeLog>> ListAsync(string entityType, int entityId, DateTime sinceUtc, int take,
        CancellationToken ct) =>
        await db.AdminChangeLogs.AsNoTracking()
            .Where(l => l.EntityType == entityType && l.EntityId == entityId && l.ChangedAt >= sinceUtc)
            .OrderByDescending(l => l.ChangedAt).ThenByDescending(l => l.Id)
            .Take(take)
            .ToListAsync(ct);

    /// <summary>לפי המפתח הראשי, רק אם הרשומה שייכת לישות.</summary>
    public Task<AdminChangeLog?> GetAsync(string entityType, int entityId, long id, CancellationToken ct) =>
        db.AdminChangeLogs.AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == id && l.EntityType == entityType && l.EntityId == entityId, ct);

    /// <summary>פעולה אחת במסד, לפי האינדקס על ChangedAt.</summary>
    public Task<int> PurgeAsync(DateTime beforeUtc, CancellationToken ct) =>
        db.AdminChangeLogs.Where(l => l.ChangedAt < beforeUtc).ExecuteDeleteAsync(ct);
}
