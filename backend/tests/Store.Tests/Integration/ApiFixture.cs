using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Store.DAL;
using Store.DAL.External.Nedarim;
using Store.Tests.Api;
using Testcontainers.MsSql;

namespace Store.Tests.Integration;

/// <summary>כל הבדיקות שמשתמשות במסד אמיתי רצות באוסף אחד, אחת אחרי השנייה, על מסד משותף.</summary>
[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "SqlServer";
}

/// <summary>
/// מסד SQL Server אמיתי ל-Integration Tests, עם כל המיגרציות, וה-API מחובר אליו.
/// אם מוגדר משתנה הסביבה STORE_TEST_SQL (שרת מקומי, למשל "Server=localhost;Trusted_Connection=True;TrustServerCertificate=True"),
/// נוצר מסד זמני על השרת ונמחק בסוף. אחרת עולה SQL Server ב-Docker דרך Testcontainers (כך ב-CI).
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@store.test";
    public const string PublicBaseUrl = "http://localhost:4200";
    public const string StoreNotificationEmail = "store@store.test";

    /// <summary>נדרים פלוס מדומה, משותף לכל הבדיקות: כל בדיקה מוסיפה עסקאות עם מזהה ייחודי משלה.</summary>
    public FakeNedarimClient Nedarim { get; } = new();

    private MsSqlContainer? _container;
    private bool _isLocalDatabase;

    public string ConnectionString { get; private set; } = "";
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    /// <summary>מקים את המסד, מריץ מיגרציות ומפעיל את ה-API (כולל יצירת התפקידים והמנהלת).</summary>
    public async Task InitializeAsync()
    {
        var localServer = Environment.GetEnvironmentVariable("STORE_TEST_SQL");
        var databaseName = $"FurnitureStore_Test_{Guid.NewGuid():N}";

        if (!string.IsNullOrWhiteSpace(localServer))
        {
            _isLocalDatabase = true;
            ConnectionString = new SqlConnectionStringBuilder(localServer) { InitialCatalog = databaseName }.ConnectionString;
        }
        else
        {
            // תמונה עם Full-Text (החיפוש, T-13), נבנית מ-Docker/mssql-fts/Dockerfile. התמונה הרשמית לא כוללת אותו.
            var image = new ImageFromDockerfileBuilder()
                .WithDockerfileDirectory(CommonDirectoryPath.GetProjectDirectory(), "Docker/mssql-fts")
                .WithName("furniturestore-mssql-fts:2022")
                .WithCleanUp(false)
                .Build();
            await image.CreateAsync();

            _container = new MsSqlBuilder(image.FullName).Build();
            await _container.StartAsync();
            ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
            {
                InitialCatalog = databaseName,
            }.ConnectionString;
        }

        await using (var db = CreateDbContext())
        {
            await db.Database.MigrateAsync();
        }

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", ConnectionString);
            builder.UseSetting("Store:PublicBaseUrl", PublicBaseUrl);
            builder.UseSetting("Store:InitialAdminEmail", AdminEmail);
            builder.UseSetting("Store:SeedIdentityOnStartup", "true");
            builder.UseSetting("RateLimiting:AuthPermitPerMinute", "1000");
            builder.UseSetting("RateLimiting:SearchPermitPerMinute", "10000");
            builder.UseSetting("RateLimiting:CartPermitPerMinute", "10000");
            builder.UseSetting("RateLimiting:CheckoutPermitPerMinute", "10000");
            builder.UseSetting("RateLimiting:PaymentCallbackPermitPerMinute", "10000");
            builder.UseSetting("RateLimiting:OrderStatusPermitPerMinute", "10000");
            // הבדיקות קוראות את המיילים ישירות מהתור, ומשימת הרקע הייתה משנה אותם באמצע.
            builder.UseSetting("Email:OutboxJobEnabled", "false");
            // ניקוי הסלים נבדק ישירות דרך השירות, בלי משימת רקע שרצה במקביל לבדיקות.
            builder.UseSetting("Cart:CleanupJobEnabled", "false");
            builder.UseSetting("Orders:ExpiryJobEnabled", "false");
            builder.UseSetting("Store:NotificationEmail", StoreNotificationEmail);
            builder.ConfigureTestServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(AdminProbeController).Assembly);
                services.AddSingleton<INedarimClient>(Nedarim);
            });
        });

        // יצירת השרת מריצה את ה-Seed של התפקידים והמנהלת.
        _ = Factory.Server;
    }

    /// <summary>DbContext חדש מול מסד הבדיקה, לבדיקת התוצאות ישירות בטבלאות.</summary>
    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options);

    /// <summary>
    /// מחכה שאינדקס ה-Full-Text יסיים לעדכן את השינויים האחרונים במוצרים. האינדקס מתעדכן ברקע כמה שניות אחרי השמירה,
    /// ובדיקת חיפוש מיד אחרי יצירת נתונים הייתה מקבלת תוצאות חלקיות.
    /// </summary>
    public async Task WaitForFullTextAsync()
    {
        const string sql = """
            SELECT CAST(CASE WHEN FULLTEXTCATALOGPROPERTY('ProductSearchCatalog', 'PopulateStatus') = 0
                              AND OBJECTPROPERTYEX(OBJECT_ID('dbo.Products'), 'TableFulltextPendingChanges') = 0
                         THEN 1 ELSE 0 END AS bit) AS Value
            """;
        await using var db = CreateDbContext();
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if (await db.Database.SqlQueryRaw<bool>(sql).SingleAsync())
            {
                return;
            }

            await Task.Delay(250);
        }

        throw new TimeoutException("The full-text index did not catch up within 60 seconds.");
    }

    /// <summary>מכבה את ה-API ומוחק את המסד הזמני, או את הקונטיינר.</summary>
    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();

        if (_isLocalDatabase)
        {
            await using var db = CreateDbContext();
            await db.Database.EnsureDeletedAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
