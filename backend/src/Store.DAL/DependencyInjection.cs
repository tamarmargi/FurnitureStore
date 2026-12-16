using Store.DAL.External.Nedarim;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Store.DAL.Entities;
using Store.DAL.External.Email;
using Store.DAL.External.Turnstile;
using Store.DAL.Repositories;
using Store.DAL.Seeding;

namespace Store.DAL;

/// <summary>הגדרות שכבת הנתונים, נבנות ב-Program מתוך appsettings.</summary>
public sealed record DalOptions
{
    public required string? ConnectionString { get; init; }

    /// <summary>תיקייה לכתיבת מיילים כקבצים (פיתוח בלבד). null = אין שליחת מיילים, והם נשארים בתור.</summary>
    public string? EmailPickupFolder { get; init; }

    /// <summary>המפתח הסודי של Cloudflare Turnstile. ריק = בלי בדיקת ספאם (פיתוח).</summary>
    public string? TurnstileSecretKey { get; init; }
}

public static class DependencyInjection
{
    /// <summary>
    /// רושם את שכבת הנתונים: DbContext מול SQL Server, ה-Repositories, ושולח המיילים אם הוגדר.
    /// נכשל כבר בעלייה אם חסרה מחרוזת חיבור.
    /// </summary>
    public static IServiceCollection AddDal(this IServiceCollection services, DalOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            throw new InvalidOperationException("Missing connection string 'ConnectionStrings:Default'.");
        }

        // ניסיון חוזר אוטומטי בתקלה זמנית (למשל SQL Server שעוד עולה, או ניתוק רגעי ברשת).
        services.AddDbContext<AppDbContext>(o => o.UseSqlServer(options.ConnectionString,
            sql => sql.EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(10), errorNumbersToAdd: null)));
        services.AddScoped<IEmailOutboxRepository, EmailOutboxRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICatalogLookupRepository, CatalogLookupRepository>();
        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IAdminOrderRepository, AdminOrderRepository>();
        services.AddScoped<IAdminPaymentRepository, AdminPaymentRepository>();
        services.AddScoped<IDashboardRepository, DashboardRepository>();
        services.AddScoped<ILeadRepository, LeadRepository>();
        services.AddScoped<IContentRepository, ContentRepository>();
        services.AddScoped<IAdminCategoryRepository, AdminCategoryRepository>();
        services.AddScoped<IAdminAttributeRepository, AdminAttributeRepository>();
        services.AddScoped<IAdminProductRepository, AdminProductRepository>();
        services.AddScoped<IAdminChangeLogRepository, AdminChangeLogRepository>();

        // HttpClient אחד ל-Turnstile: חיבורים שמתחדשים כל 5 דקות (שינויי DNS), ועד 5 שניות לבקשה.
        services.AddSingleton<ITurnstileVerifier>(sp => new CloudflareTurnstileVerifier(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            {
                Timeout = TimeSpan.FromSeconds(5),
            },
            new TurnstileOptions { SecretKey = options.TurnstileSecretKey },
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<CloudflareTurnstileVerifier>>()));
        services.AddScoped<IPaymentRepository, PaymentRepository>();

        // עד שיתקבלו פרטי החיבור והתיעוד מנדרים פלוס, אף עסקה לא מאומתת (D14), ולכן אף הזמנה לא מסומנת כשולמה.
        services.AddSingleton<INedarimClient, UnconfiguredNedarimClient>();
        services.AddScoped<ITransactionRunner, TransactionRunner>();
        services.AddScoped<DatabaseMigrator>();
        services.AddScoped<DatabaseSeeder>();

        // מפתחות ההצפנה של העוגיות במסד, משותפים לכל הפעלה ולכל שרת.
        services.AddDataProtection()
            .SetApplicationName("FurnitureStore")
            .PersistKeysToDbContext<AppDbContext>();

        if (!string.IsNullOrWhiteSpace(options.EmailPickupFolder))
        {
            services.AddSingleton<IEmailSender>(new FileEmailSender(options.EmailPickupFolder));
        }

        return services;
    }

    /// <summary>רושם את מאגרי Identity (משתמשים ותפקידים) מעל AppDbContext. נקרא מ-AddBl, שמגדיר את כללי Identity.</summary>
    public static IdentityBuilder AddDalIdentityStores(this IdentityBuilder builder)
    {
        return builder.AddEntityFrameworkStores<AppDbContext>();
    }
}
