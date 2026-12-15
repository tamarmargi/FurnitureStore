using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Admin;
using Store.DAL.Repositories;

namespace Store.BL.Services.Admin;

/// <summary>לוח הבקרה בניהול (F29).</summary>
public interface IDashboardQueryService
{
    /// <summary>המדדים, מה-Cache (עד דקה) או מחושבים עכשיו.</summary>
    Task<DashboardStatsDto> GetAsync(CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository וה-Cache.</summary>
public sealed class DashboardQueryService(IDashboardRepository dashboard, IDashboardCache cache) : IDashboardQueryService
{
    /// <summary>היום והחודש לפי שעון ישראל, מומרים לגבולות UTC; המחזור = ששולם החודש פחות ההחזרים שנרשמו ביומן החודש.</summary>
    public Task<DashboardStatsDto> GetAsync(CancellationToken ct) => cache.GetAsync(async token =>
    {
        var row = await dashboard.GetAsync(PeriodAt(DateTime.UtcNow), token);
        return new DashboardStatsDto(
            row.PaidToday,
            row.PaidThisMonth - row.RefundedThisMonth,
            row.AwaitingScheduling,
            row.DeliveriesToday,
            row.NewLeads,
            row.PaymentsNeedingAttention,
            row.OutOfStockProducts,
            DateTime.UtcNow);
    }, ct);

    /// <summary>גבולות היום והחודש בשעון ישראל ברגע nowUtc, ב-UTC (כולל ימי מעבר לשעון קיץ וחורף).</summary>
    public static DashboardPeriod PeriodAt(DateTime nowUtc)
    {
        var today = DateOnly.FromDateTime(IsraelTime.FromUtc(nowUtc));
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        return new DashboardPeriod(
            IsraelTime.StartOfDayUtc(today),
            IsraelTime.StartOfDayUtc(today.AddDays(1)),
            IsraelTime.StartOfDayUtc(monthStart),
            IsraelTime.StartOfDayUtc(monthStart.AddMonths(1)),
            today);
    }
}
