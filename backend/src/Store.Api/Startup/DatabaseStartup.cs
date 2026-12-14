using System.Diagnostics;
using Store.BL.Services.Account;
using Store.BL.Services.Maintenance;

namespace Store.Api.Startup;

/// <summary>
/// פקודות מסד משורת הפקודה, במקום להפעיל את השרת:
/// <c>--migrate</c> מעדכן את מבנה המסד, <c>--seed</c> גם יוצר מחדש נתוני בדיקה בכמות קטנה לפיתוח,
/// ו-<c>--seed-full</c> יוצר את הכמות המלאה של התוכנית (T-03) למדידת ביצועים.
/// </summary>
public static class DatabaseStartup
{
    private const string MigrateCommand = "--migrate";
    private const string SeedCommand = "--seed";
    private const string SeedFullCommand = "--seed-full";

    /// <summary>האם התבקשה פקודת מסד.</summary>
    public static bool IsDatabaseCommand(string[] args) => args.Contains(MigrateCommand) || args.Contains(SeedCommand) || args.Contains(SeedFullCommand);

    /// <summary>הארגומנטים בלי פקודות המסד, כדי ש-ASP.NET לא ינסה לקרוא אותן כהגדרות.</summary>
    public static string[] WithoutDatabaseCommands(string[] args) =>
        args.Where(a => a is not MigrateCommand and not SeedCommand and not SeedFullCommand).ToArray();

    /// <summary>
    /// מריץ מיגרציות, ובפקודות --seed / --seed-full גם יוצר את התפקידים, המנהלת ונתוני הבדיקה.
    /// שתיהן מוחקות נתונים, ולכן מותרות רק בסביבת Development וכשמוגדר במפורש Store:AllowDemoSeed=true
    /// (קיים רק ב-appsettings.Development.json). כך הרצה בטעות מול מסד של שרת אמיתי נחסמת.
    /// </summary>
    public static async Task RunDatabaseCommandAsync(this WebApplication app, string[] args)
    {
        var full = args.Contains(SeedFullCommand);
        var seed = full || args.Contains(SeedCommand);
        if (seed && (!app.Environment.IsDevelopment() || !app.Configuration.GetValue("Store:AllowDemoSeed", false)))
        {
            throw new InvalidOperationException(
                "--seed deletes the catalog, orders, payments, leads, carts and coupons. " +
                "It runs only in the Development environment with Store:AllowDemoSeed=true.");
        }

        var stopwatch = Stopwatch.StartNew();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDatabaseMaintenance>().MigrateAsync(CancellationToken.None);
        }

        app.Logger.LogInformation("Database migrated");

        if (seed)
        {
            await app.SeedIdentityAsync();
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IDatabaseMaintenance>()
                .SeedDemoDataAsync(full ? DemoDataSize.Full : DemoDataSize.Development, CancellationToken.None);
            app.Logger.LogInformation("Test data created in {Seconds:0} seconds", stopwatch.Elapsed.TotalSeconds);
        }
    }

    /// <summary>יוצר את התפקידים ואת המנהלת הראשונה. אם המסד לא זמין או שלא הורצו מיגרציות, כותב הודעה ברורה ועוצר.</summary>
    public static async Task SeedIdentityAsync(this WebApplication app)
    {
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync();
        }
        catch (Exception ex)
        {
            app.Logger.LogCritical(ex,
                "Startup stopped: could not create roles and the initial admin. Check the database connection and that migrations ran");
            throw;
        }
    }
}
