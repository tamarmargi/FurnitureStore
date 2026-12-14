using Store.BL.Services.Orders;

namespace Store.Api.BackgroundJobs;

/// <summary>
/// משימת רקע שמבטלת הזמנות שלא שולמו 24 שעות, פעם בשעה. שרת אחד בלבד (D8); הביטול בטוח גם אם ירוץ פעמיים.
/// </summary>
public sealed class OrderExpiryJob(IServiceScopeFactory scopeFactory, ILogger<OrderExpiryJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>לולאה עד כיבוי השרת. כל סבב רץ ב-Scope משלו, ושגיאה בסבב אחד לא עוצרת את הבאים.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IOrderCommandService>().CancelExpiredPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Pending order expiry failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
