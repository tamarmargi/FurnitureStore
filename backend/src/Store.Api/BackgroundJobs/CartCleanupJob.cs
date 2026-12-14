using Store.BL.Services.Cart;

namespace Store.Api.BackgroundJobs;

/// <summary>
/// משימת רקע שמוחקת סלי אורח שלא השתנו 30 יום, פעם בשש שעות. שרת אחד בלבד (D8); המחיקה בטוחה גם אם תרוץ פעמיים.
/// </summary>
public sealed class CartCleanupJob(IServiceScopeFactory scopeFactory, ILogger<CartCleanupJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    /// <summary>לולאה עד כיבוי השרת. כל סבב רץ ב-Scope משלו, ושגיאה בסבב אחד לא עוצרת את הבאים.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ICartCommandService>().DeleteExpiredGuestCartsAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Guest cart cleanup failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
