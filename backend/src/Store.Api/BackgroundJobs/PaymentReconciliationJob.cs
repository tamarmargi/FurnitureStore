using Microsoft.Extensions.Options;
using Store.BL.Services.Payments;

namespace Store.Api.BackgroundJobs;

/// <summary>
/// משימת רקע שמריצה את ההתאמה מול היסטוריית העסקאות בנדרים פלוס (T-35, D82), כל Nedarim:ReconcileInterval (ברירת
/// מחדל שעה; המכסה היא 20 פניות בשעה). שרת אחד בלבד (D8); סבב כפול בטוח, כי עסקה שכבר נקלטה מדולגת.
/// </summary>
public sealed class PaymentReconciliationJob(
    IServiceScopeFactory scopeFactory,
    IOptions<NedarimPaymentOptions> options,
    ILogger<PaymentReconciliationJob> logger) : BackgroundService
{
    /// <summary>לולאה עד כיבוי השרת. כל סבב רץ ב-Scope משלו, ושגיאה בסבב אחד לא עוצרת את הבאים.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = options.Value.ReconcileInterval < TimeSpan.FromMinutes(5) ? TimeSpan.FromMinutes(5) : options.Value.ReconcileInterval;
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>().RunAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Payment reconciliation failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
