using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>שורה ברשימת הפניות בניהול (F31, D66). Email מוצג כשאין טלפון (D71). MessageStart = תחילת ההודעה, לתצוגה מקוצרת.</summary>
public sealed record AdminLeadListRow(
    int Id,
    LeadType Type,
    LeadStatus Status,
    string Name,
    string Phone,
    string? Email,
    int? ProductId,
    string? ProductName,
    string? City,
    string? MessageStart,
    bool IsSpam,
    bool HasNote,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    byte[] RowVersion);

/// <summary>שינוי סטטוס בהיסטוריה של פנייה.</summary>
public sealed record AdminLeadHistoryRow(LeadStatus? PreviousStatus, LeadStatus NewStatus, DateTime ChangedAt, string ChangedBy);

/// <summary>פנייה מלאה לחלון הצד בניהול, עם המוצר וההיסטוריה.</summary>
public sealed record AdminLeadRow(
    int Id,
    LeadType Type,
    LeadStatus Status,
    string Name,
    string Phone,
    string? Email,
    int? ProductId,
    string? ProductName,
    string? ProductSlug,
    string? OptionsSnapshot,
    string? Message,
    string? City,
    string? DesiredDimensions,
    DateTime ConsentAt,
    bool IsSpam,
    string? InternalNote,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    byte[] RowVersion,
    IReadOnlyList<AdminLeadHistoryRow> History);

/// <summary>
/// סינון רשימת הפניות: סטטוס, סוג, ספאם, וחיפוש — ספרות = תחילת הטלפון (מנורמל), טקסט = חלק מהשם (באותיות גדולות).
/// </summary>
public sealed record AdminLeadFilter(
    LeadStatus? Status,
    LeadType? Type,
    bool? Spam,
    string? PhonePrefix,
    string? NameTerm,
    int Skip,
    int Take);

/// <summary>ניהול הפניות (F31, D66): רשימה, פנייה מלאה, עדכון סטטוס/הערה/ספאם ומחיקה.</summary>
public interface IAdminLeadRepository
{
    /// <summary>עמוד של פניות לפי הסינון, החדשות קודם.</summary>
    Task<Page<AdminLeadListRow>> QueryAsync(AdminLeadFilter filter, CancellationToken ct);

    /// <summary>פנייה מלאה לקריאה, או null.</summary>
    Task<AdminLeadRow?> GetAsync(int id, CancellationToken ct);

    /// <summary>פנייה לעדכון או למחיקה, או null.</summary>
    Task<Lead?> FindForUpdateAsync(int id, CancellationToken ct);

    /// <summary>מוסיף שורה להיסטוריית הסטטוס.</summary>
    void AddHistory(LeadStatusHistory history);

    /// <summary>מוחק פנייה (וההיסטוריה שלה נמחקת איתה, Cascade).</summary>
    void Remove(Lead lead);

    /// <summary>שומר. false כשהפנייה השתנתה או נמחקה במקביל (RowVersion); אז השינויים נזרקים.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>שוכח את מה שנטען.</summary>
    void ClearTracking();
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminLeadRepository(AppDbContext db) : IAdminLeadRepository
{
    private const int MessageStartLength = 120;

    /// <summary>סינון ומיון במסד, Projection לשורה, ואז עמוד אחד.</summary>
    public Task<Page<AdminLeadListRow>> QueryAsync(AdminLeadFilter filter, CancellationToken ct)
    {
        var query = db.Leads.AsNoTracking();
        if (filter.Status is { } status)
        {
            query = query.Where(l => l.Status == status);
        }

        if (filter.Type is { } type)
        {
            query = query.Where(l => l.Type == type);
        }

        if (filter.Spam is { } spam)
        {
            query = query.Where(l => l.IsSpam == spam);
        }

        if (!string.IsNullOrEmpty(filter.PhonePrefix))
        {
            query = query.Where(l => l.Phone.StartsWith(filter.PhonePrefix));
        }

        if (!string.IsNullOrEmpty(filter.NameTerm))
        {
            // חלק מהשם (גם שם משפחה): LIKE '%X%' על כ-20,000 שורות, על השם המנורמל — בלי תלות ב-Collation.
            query = query.Where(l => l.NormalizedName.Contains(filter.NameTerm));
        }

        return query
            .OrderByDescending(l => l.CreatedAt).ThenByDescending(l => l.Id)
            .Select(l => new AdminLeadListRow(l.Id, l.Type, l.Status, l.Name, l.Phone, l.Email, l.ProductId,
                l.Product != null ? l.Product.Name : null, l.City,
                l.Message == null ? null : l.Message.Substring(0, MessageStartLength),
                l.IsSpam, l.InternalNote != null, l.CreatedAt, l.UpdatedAt, l.RowVersion))
            .ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>לפי המפתח הראשי, עם המוצר וההיסטוריה לפי הזמן.</summary>
    public Task<AdminLeadRow?> GetAsync(int id, CancellationToken ct) =>
        db.Leads.AsNoTracking()
            .Where(l => l.Id == id)
            .Select(l => new AdminLeadRow(l.Id, l.Type, l.Status, l.Name, l.Phone, l.Email, l.ProductId,
                l.Product != null ? l.Product.Name : null, l.Product != null ? l.Product.Slug : null,
                l.OptionsSnapshot, l.Message, l.City, l.DesiredDimensions, l.ConsentAt, l.IsSpam, l.InternalNote,
                l.CreatedAt, l.UpdatedAt, l.RowVersion,
                l.StatusHistory.OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
                    .Select(h => new AdminLeadHistoryRow(h.PreviousStatus, h.NewStatus, h.ChangedAt, h.ChangedBy))
                    .ToList()))
            .FirstOrDefaultAsync(ct);

    /// <summary>לפי המפתח הראשי, עם מעקב.</summary>
    public Task<Lead?> FindForUpdateAsync(int id, CancellationToken ct) =>
        db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct);

    /// <summary>מסמן להוספה.</summary>
    public void AddHistory(LeadStatusHistory history) => db.LeadStatusHistory.Add(history);

    /// <summary>מסמן למחיקה.</summary>
    public void Remove(Lead lead) => db.Leads.Remove(lead);

    /// <summary>RowVersion = false; כל שגיאה אחרת נזרקת.</summary>
    public async Task<bool> TrySaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();
}
