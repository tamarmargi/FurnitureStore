using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>גבולות הזמן של לוח הבקרה, ב-UTC, לפי היום והחודש בשעון ישראל.</summary>
public sealed record DashboardPeriod(
    DateTime TodayStartUtc,
    DateTime TomorrowStartUtc,
    DateTime MonthStartUtc,
    DateTime NextMonthStartUtc,
    DateOnly Today);

/// <summary>המדדים של לוח הבקרה, כפי שחושבו במסד.</summary>
public sealed record DashboardRow(
    int PaidToday,
    decimal PaidThisMonth,
    decimal RefundedThisMonth,
    int AwaitingScheduling,
    int DeliveriesToday,
    int NewLeads,
    int PaymentsNeedingAttention,
    int OutOfStockProducts);

/// <summary>Aggregations של לוח הבקרה בניהול (F29).</summary>
public interface IDashboardRepository
{
    /// <summary>כל המדדים, כל אחד בשאילתת COUNT או SUM אחת במסד.</summary>
    Task<DashboardRow> GetAsync(DashboardPeriod period, CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext. השאילתות רצות אחת אחרי השנייה (DbContext אחד לא תומך במקביל).</summary>
public sealed class DashboardRepository(AppDbContext db) : IDashboardRepository
{
    /// <summary>
    /// לפי האינדקסים: (PaidAt, Total) (שולמו היום והחודש), (RecordedAt, Amount) ביומן ההחזרים, (Status, CreatedAt)
    /// (ממתינות לתיאום והובלות היום), (Status, CreatedAt) של הפניות, (AttentionReason, ResolvedAt) של העסקאות, ו-Status
    /// של המוצרים.
    /// </summary>
    public async Task<DashboardRow> GetAsync(DashboardPeriod period, CancellationToken ct)
    {
        var orders = db.Orders.AsNoTracking();

        var paidToday = await orders.CountAsync(
            o => o.PaidAt >= period.TodayStartUtc && o.PaidAt < period.TomorrowStartUtc, ct);
        var paidThisMonth = await orders
            .Where(o => o.PaidAt >= period.MonthStartUtc && o.PaidAt < period.NextMonthStartUtc)
            .SumAsync(o => (decimal?)o.Total, ct) ?? 0;
        var refundedThisMonth = await db.OrderRefunds.AsNoTracking()
            .Where(r => r.RecordedAt >= period.MonthStartUtc && r.RecordedAt < period.NextMonthStartUtc)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0;

        // תנאי מפורש ולא Contains על מערך, כדי שיתורגם ל-IN עם ערכים קבועים ולא לפרמטר JSON (אומדן שורות טוב יותר).
        var awaitingScheduling = await orders.CountAsync(o => o.Status == OrderStatus.Paid
            || o.Status == OrderStatus.InProduction || o.Status == OrderStatus.ReadyForDelivery, ct);
        var deliveriesToday = await orders.CountAsync(
            o => o.Status == OrderStatus.DeliveryScheduled && o.DeliveryDate == period.Today, ct);
        var newLeads = await db.Leads.AsNoTracking().CountAsync(l => l.Status == LeadStatus.New && !l.IsSpam, ct);
        var paymentsNeedingAttention = await db.PaymentTransactions.AsNoTracking().CountAsync(
            p => p.AttentionReason != PaymentAttentionReason.None && p.ResolvedAt == null, ct);
        var outOfStock = await db.Products.AsNoTracking().CountAsync(
            p => p.Status == ProductStatus.Published && p.SaleType == SaleType.Purchase && !p.IsInStock, ct);

        return new DashboardRow(paidToday, paidThisMonth, refundedThisMonth, awaitingScheduling, deliveriesToday,
            newLeads, paymentsNeedingAttention, outOfStock);
    }
}
