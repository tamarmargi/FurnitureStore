using Store.BL.Services.Products;

namespace Store.Api.BackgroundJobs;

/// <summary>
/// משימת רקע שמוחקת מיומן השינויים רשומות בנות יותר מ-90 יום (R7), פעם ביום. שרת אחד בלבד (D8); המחיקה בטוחה גם אם
/// תרוץ פעמיים.
/// </summary>
public sealed class ChangeLogCleanupJob(IServiceScopeFactory scopeFactory, ILogger<ChangeLogCleanupJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    /// <summary>לולאה עד כיבוי השרת. כל סבב רץ ב-Scope משלו, ושגיאה בסבב אחד לא עוצרת את הבאים.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IAdminProductEditService>().PurgeHistoryAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Change log cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
