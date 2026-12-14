using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>גישה לתור המיילים (Outbox).</summary>
public interface IEmailOutboxRepository
{
    /// <summary>מוסיף מייל לתור ושומר מיד.</summary>
    Task EnqueueAsync(string to, string template, string payloadJson, CancellationToken ct);

    /// <summary>מחזיר עד batchSize מיילים שממתינים ושהגיע זמן השליחה שלהם, הישנים קודם.</summary>
    Task<IReadOnlyList<EmailOutboxMessage>> GetDueAsync(int batchSize, DateTime nowUtc, CancellationToken ct);

    /// <summary>שומר את השינויים בהודעות שנטענו (נשלחה, נכשלה, ניסיון נוסף).</summary>
    Task SaveChangesAsync(CancellationToken ct);
}
