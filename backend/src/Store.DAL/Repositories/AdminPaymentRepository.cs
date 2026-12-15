using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>אילו עסקאות להציג ברשימת התשלומים לטיפול.</summary>
public enum AdminPaymentState { Open, Resolved, All }

/// <summary>סינון רשימת התשלומים לטיפול. Resolved ו-All כוללים רק עסקאות שהייתה להן סיבה לטיפול.</summary>
public sealed record AdminPaymentFilter(AdminPaymentState State, int Skip, int Take);

/// <summary>גישה לעסקאות התשלום בממשק הניהול (F34): רשימת הטיפול, עסקה אחת, וסגירת התראה.</summary>
public interface IAdminPaymentRepository
{
    /// <summary>עמוד אחד של עסקאות לטיפול, מהחדשה לישנה, עם הספירה הכוללת. הכול במסד.</summary>
    Task<Page<AdminPaymentRow>> QueryAsync(AdminPaymentFilter filter, CancellationToken ct);

    /// <summary>עסקה אחת לקריאה בלבד, או null אם אין כזו.</summary>
    Task<AdminPaymentRow?> GetAsync(int id, CancellationToken ct);

    /// <summary>העסקה לעדכון, או null אם אין כזו.</summary>
    Task<PaymentTransaction?> FindForUpdateAsync(int id, CancellationToken ct);

    /// <summary>false כשהעסקה השתנתה במקביל (RowVersion); אז השינויים נזרקים.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminPaymentRepository(AppDbContext db) : IAdminPaymentRepository
{
    /// <summary>Projection אחד לשורה, כולל מספר ההזמנה (אם יש).</summary>
    private static readonly Expression<Func<PaymentTransaction, AdminPaymentRow>> ToRow = p => new AdminPaymentRow(
        p.Id,
        p.OrderId,
        p.Order != null ? p.Order.OrderNumber : null,
        p.ProviderTransactionId,
        p.Amount,
        p.Installments,
        p.ApprovalNumber,
        p.Status,
        p.Source,
        p.AttentionReason,
        p.ReceivedAt,
        p.ResolvedAt,
        p.ResolvedBy,
        p.ResolutionNote,
        p.RowVersion);

    /// <summary>
    /// לפי האינדקס (AttentionReason, ResolvedAt): פתוחות = יש סיבה ולא טופלו; טופלו = יש סיבה וטופלו. מיון לפי
    /// ReceivedAt ואז Id, כדי שהדפדוף יהיה יציב.
    /// </summary>
    public Task<Page<AdminPaymentRow>> QueryAsync(AdminPaymentFilter filter, CancellationToken ct)
    {
        var query = db.PaymentTransactions.AsNoTracking()
            .Where(p => p.AttentionReason != PaymentAttentionReason.None);

        query = filter.State switch
        {
            AdminPaymentState.Open => query.Where(p => p.ResolvedAt == null),
            AdminPaymentState.Resolved => query.Where(p => p.ResolvedAt != null),
            _ => query,
        };

        return query
            .OrderByDescending(p => p.ReceivedAt).ThenByDescending(p => p.Id)
            .Select(ToRow)
            .ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>לפי המפתח הראשי.</summary>
    public Task<AdminPaymentRow?> GetAsync(int id, CancellationToken ct) =>
        db.PaymentTransactions.AsNoTracking().Where(p => p.Id == id).Select(ToRow).FirstOrDefaultAsync(ct);

    /// <summary>לפי המפתח הראשי, במעקב לעדכון.</summary>
    public Task<PaymentTransaction?> FindForUpdateAsync(int id, CancellationToken ct) =>
        db.PaymentTransactions.FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>התנגשות RowVersion = false, וה-ChangeTracker מתנקה כדי שהקריאה הבאה תטען נתונים טריים.</summary>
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
}
