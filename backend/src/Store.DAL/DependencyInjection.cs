using Store.DAL.External.Nedarim;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Store.DAL.Entities;
using Amazon;
using Amazon.S3;
using Store.DAL.External.Email;
using Store.DAL.External.Images;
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

    /// <summary>שליחה אמיתית ב-SMTP (Email:Smtp). כשמוגדר שרת היא גוברת על התיקייה; בלי שרת — כבויה.</summary>
    public SmtpOptions? Smtp { get; init; }

    /// <summary>שם השולח במיילים כשלא הוגדר Email:Smtp:FromName.</summary>
    public string StoreName { get; init; } = "";

    /// <summary>המפתח הסודי של Cloudflare Turnstile. ריק = בלי בדיקת ספאם (פיתוח).</summary>
    public string? TurnstileSecretKey { get; init; }

    /// <summary>איפה נשמרות התמונות שמועלות (T-53). LocalPath כאן כבר נתיב מלא.</summary>
    public ImageStorageOptions Images { get; init; } = new();

    /// <summary>פרטי החיבור לנדרים פלוס (הסעיף "Nedarim"). ריק = אי אפשר לפתוח עסקאות, והתשלום לא זמין.</summary>
    public NedarimClientOptions Nedarim { get; init; } = new();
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
        services.AddScoped<IAdminLeadRepository, AdminLeadRepository>();
        services.AddScoped<IContentRepository, ContentRepository>();
        services.AddScoped<IAdminCategoryRepository, AdminCategoryRepository>();
        services.AddScoped<IAdminAttributeRepository, AdminAttributeRepository>();
        services.AddScoped<IAdminProductRepository, AdminProductRepository>();
        services.AddScoped<IAdminChangeLogRepository, AdminChangeLogRepository>();
        services.AddScoped<ICouponRepository, CouponRepository>();
        services.AddScoped<IUserAddressRepository, UserAddressRepository>();

        // HttpClient אחד ל-Turnstile: חיבורים שמתחדשים כל 5 דקות (שינויי DNS), ועד 5 שניות לבקשה.
        services.AddSingleton<ITurnstileVerifier>(sp => new CloudflareTurnstileVerifier(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            {
                Timeout = TimeSpan.FromSeconds(5),
            },
            new TurnstileOptions { SecretKey = options.TurnstileSecretKey },
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<CloudflareTurnstileVerifier>>()));
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        AddImages(services, options.Images);

        // HttpClient אחד לנדרים פלוס, בלי הלוג המובנה של HttpClient (כתובת ההיסטוריה כוללת את מפתח ה-API). עד 20 שניות.
        services.AddSingleton<INedarimClient>(sp => new NedarimClient(
            new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            {
                Timeout = TimeSpan.FromSeconds(20),
            },
            options.Nedarim,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<NedarimClient>>()));
        services.AddScoped<ITransactionRunner, TransactionRunner>();
        services.AddScoped<DatabaseMigrator>();
        services.AddScoped<DatabaseSeeder>();

        // מפתחות ההצפנה של העוגיות במסד, משותפים לכל הפעלה ולכל שרת.
        services.AddDataProtection()
            .SetApplicationName("FurnitureStore")
            .PersistKeysToDbContext<AppDbContext>();

        AddEmailSender(services, options);

        return services;
    }

    /// <summary>
    /// בוחר איך המיילים יוצאים: SMTP אמיתי כשמוגדר שרת (נכשל בעלייה בלי כתובת שולח), אחרת קבצים בתיקייה (פיתוח), ובלי
    /// שניהם — אין שולח, והמיילים מחכים בתור.
    /// </summary>
    private static void AddEmailSender(IServiceCollection services, DalOptions options)
    {
        if (options.Smtp is { IsEnabled: true } smtp)
        {
            if (string.IsNullOrWhiteSpace(smtp.FromAddress) || !MimeKit.MailboxAddress.TryParse(smtp.FromAddress, out _))
            {
                throw new InvalidOperationException("Email:Smtp:FromAddress must be a valid address when Email:Smtp:Host is set.");
            }

            services.AddSingleton<IEmailSender>(new SmtpEmailSender(smtp, options.StoreName));
        }
        else if (!string.IsNullOrWhiteSpace(options.EmailPickupFolder))
        {
            services.AddSingleton<IEmailSender>(new FileEmailSender(options.EmailPickupFolder));
        }
    }

    /// <summary>
    /// עיבוד התמונות, ואחסון לפי Images:Provider: תיקייה על השרת (Local), או S3 (נכשל בעלייה כשחסרים Bucket, אזור או
    /// כתובת https של ה-CDN).
    /// </summary>
    private static void AddImages(IServiceCollection services, ImageStorageOptions images)
    {
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        if (string.Equals(images.Provider, "S3", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(images.S3Bucket) || string.IsNullOrWhiteSpace(images.S3Region))
            {
                throw new InvalidOperationException("Images:S3Bucket and Images:S3Region are required when Images:Provider is S3.");
            }

            // ב-S3 האפליקציה לא מגישה את התמונות, ולכן הכתובת חייבת להיות של ה-CDN; /media היה שומר כתובות שבורות.
            if (!Uri.TryCreate(images.PublicBaseUrl, UriKind.Absolute, out var cdn) || cdn.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("Images:PublicBaseUrl must be the https CDN address when Images:Provider is S3.");
            }

            services.AddSingleton<IAmazonS3>(new AmazonS3Client(RegionEndpoint.GetBySystemName(images.S3Region)));
            services.AddSingleton<IImageStorage>(sp =>
                new S3ImageStorage(sp.GetRequiredService<IAmazonS3>(), images.S3Bucket, images.PublicBaseUrl));
        }
        else
        {
            services.AddSingleton<IImageStorage>(new LocalImageStorage(images.LocalPath, images.PublicBaseUrl));
        }
    }

    /// <summary>רושם את מאגרי Identity (משתמשים ותפקידים) מעל AppDbContext. נקרא מ-AddBl, שמגדיר את כללי Identity.</summary>
    public static IdentityBuilder AddDalIdentityStores(this IdentityBuilder builder)
    {
        return builder.AddEntityFrameworkStores<AppDbContext>();
    }
}
