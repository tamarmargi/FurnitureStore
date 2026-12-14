using Store.BL.Services.Email;

namespace Store.Api.BackgroundJobs;

/// <summary>
/// משימת רקע ששולחת את המיילים מהתור כל 5 שניות. רצה רק כשמוגדר שולח מיילים (בפיתוח: כתיבה לקבצים).
/// שרת אחד בלבד מריץ אותה (D8); עם כמה שרתים צריך נעילה על השורות.
/// </summary>
public sealed class EmailOutboxJob(IServiceScopeFactory scopeFactory, ILogger<EmailOutboxJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>לולאה עד כיבוי השרת. כל סבב רץ ב-Scope משלו, ושגיאה בסבב אחד לא עוצרת את הבאים.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IEmailOutboxProcessor>();
                await processor.ProcessDueAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Email outbox processing failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
