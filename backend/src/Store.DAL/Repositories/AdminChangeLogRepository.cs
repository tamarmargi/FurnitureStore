using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>רשומה ביומן המרכזי, ואם הפריט נמחק מאז (יש לו רשומת מחיקה), כדי לא לקשר אליו.</summary>
public sealed record ChangeLogRow(AdminChangeLog Entry, bool ItemDeleted);

/// <summary>הפעולות שמוחקות פריט: מחיקה רגילה, ומחיקת מוצר מהרשימה.</summary>
public static class ChangeLogDeleteActions
{
    public static readonly string[] All = ["Deleted", "Bulk.Delete"];
}

/// <summary>סינון היומן המרכזי: סוג (null = הכול), חלק משם הפריט, וטווח זמן ב-UTC (from כולל, before לא).</summary>
public sealed record ChangeLogFilter(string? EntityType, string? NameTerm, DateTime? FromUtc, DateTime? BeforeUtc, int Skip, int Take);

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

    /// <summary>עמוד של היומן המרכזי לפי הסינון, מהחדש לישן.</summary>
    Task<Page<ChangeLogRow>> QueryAsync(ChangeLogFilter filter, CancellationToken ct);

    /// <summary>שומר רשומות שנוספו אחרי שהשינוי עצמו כבר נשמר (יצירה: המזהה ידוע רק אחרי השמירה).</summary>
    Task SaveChangesAsync(CancellationToken ct);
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

    /// <summary>סינון ומיון במסד, לפי האינדקסים (ChangedAt) ו-(EntityType, ChangedAt), ואז עמוד אחד.</summary>
    public Task<Page<ChangeLogRow>> QueryAsync(ChangeLogFilter filter, CancellationToken ct)
    {
        var query = db.AdminChangeLogs.AsNoTracking();
        if (filter.EntityType is { } type)
        {
            query = query.Where(l => l.EntityType == type);
        }

        if (filter.FromUtc is { } from)
        {
            query = query.Where(l => l.ChangedAt >= from);
        }

        if (filter.BeforeUtc is { } before)
        {
            query = query.Where(l => l.ChangedAt < before);
        }

        if (!string.IsNullOrEmpty(filter.NameTerm))
        {
            // Both sides in capitals (UPPER in SQL): the same on SQL Server and PostgreSQL, whatever the collation.
            var term = filter.NameTerm.ToUpperInvariant();
            query = query.Where(l => l.EntityName != null && l.EntityName.ToUpper().Contains(term));
        }

        var deletes = ChangeLogDeleteActions.All;
        return query.OrderByDescending(l => l.ChangedAt).ThenByDescending(l => l.Id)
            .Select(l => new ChangeLogRow(l, db.AdminChangeLogs.Any(d =>
                d.EntityType == l.EntityType && d.EntityId == l.EntityId && deletes.Contains(d.Action))))
            .ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>SaveChanges אחד.</summary>
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
