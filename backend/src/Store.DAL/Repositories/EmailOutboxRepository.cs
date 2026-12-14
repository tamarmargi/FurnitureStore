using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>מימוש תור המיילים מול AppDbContext.</summary>
public sealed class EmailOutboxRepository(AppDbContext db) : IEmailOutboxRepository
{
    /// <summary>מוסיף מייל במצב Pending, שמוכן לשליחה מיידית.</summary>
    public async Task EnqueueAsync(string to, string template, string payloadJson, CancellationToken ct)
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
        await db.SaveChangesAsync(ct);
    }

    /// <summary>שולף רק את ההודעות הבאות לשליחה, לפי האינדקס (Status, NextAttemptAt). ההודעות נטענות עם Tracking כדי לעדכן אותן.</summary>
    public async Task<IReadOnlyList<EmailOutboxMessage>> GetDueAsync(int batchSize, DateTime nowUtc, CancellationToken ct)
    {
        return await db.EmailOutbox
            .Where(m => m.Status == EmailStatus.Pending && m.NextAttemptAt <= nowUtc)
            .OrderBy(m => m.NextAttemptAt)
            .ThenBy(m => m.Id)
            .Take(batchSize)
            .ToListAsync(ct);
    }

    /// <summary>שומר את עדכוני הסטטוס של ההודעות.</summary>
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}
