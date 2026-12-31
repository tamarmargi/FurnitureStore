using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>המוצר שהפנייה עליו: לשם ולקישור במייל לחנות.</summary>
public sealed record LeadProductRow(int Id, string Name, string Slug, SaleType SaleType);

/// <summary>גישה לפניות מהאתר (F10, F11, F23).</summary>
public interface ILeadRepository
{
    /// <summary>המוצר אם הוא מוצג באתר (Published), אחרת null.</summary>
    Task<LeadProductRow?> GetPublishedProductAsync(int productId, CancellationToken ct);

    /// <summary>מוסיף פנייה (נשמרת ב-SaveChangesAsync).</summary>
    void Add(Lead lead);

    /// <summary>מוסיף מייל לתור, באותה שמירה של הפנייה (Outbox), כך שמייל לא נשלח על פנייה שלא נשמרה.</summary>
    void QueueEmail(string to, string template, string payloadJson);

    /// <summary>שומר הכול בטרנזקציה אחת.</summary>
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class LeadRepository(AppDbContext db) : ILeadRepository
{
    /// <summary>Projection אחד לפי המפתח.</summary>
    public Task<LeadProductRow?> GetPublishedProductAsync(int productId, CancellationToken ct) =>
        db.Products.AsNoTracking()
            .Where(p => p.Id == productId && p.Status == ProductStatus.Published)
            .Select(p => new LeadProductRow(p.Id, p.Name, p.Slug, p.SaleType))
            .FirstOrDefaultAsync(ct);

    /// <summary>מוסיף ל-ChangeTracker, עם היסטוריית הסטטוס.</summary>
    public void Add(Lead lead) => db.Leads.Add(lead);

    /// <summary>מייל ממתין לשליחה מיד.</summary>
    public void QueueEmail(string to, string template, string payloadJson)
    {
        var now = DateTime.UtcNow;
        db.EmailOutbox.Add(new EmailOutboxMessage
        {
            To = to,
            Template = template,
            PayloadJson = payloadJson,
            Status = EmailStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
        });
    }

    /// <summary>SaveChanges אחד.</summary>
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
