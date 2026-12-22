using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Store.DAL.Entities;

namespace Store.DAL;

/// <summary>
/// ה-DbContext של החנות, כולל טבלאות Identity ומפתחות ההצפנה של העוגיות (Data Protection).
/// כל ישות מוגדרת בקובץ משלה בתיקייה Configurations ונטענת כאן אוטומטית.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, AppRole, int>(options), IDataProtectionKeyContext
{
    public const string OrderNumberSequence = "OrderNumbers";

    /// <summary>
    /// מצב נתוני בדיקה בלבד: שומר CreatedAt/UpdatedAt שנקבעו מראש, במקום "עכשיו". רק DatabaseSeeder מדליק אותו,
    /// כדי שקוד רגיל (למשל שכפול מוצר) לא יוכל להכניס תאריך מבחוץ.
    /// </summary>
    internal bool PreserveExplicitTimestamps { get; set; }
    public const int FirstOrderNumber = 10001;

    /// <summary>מפתחות ההצפנה של עוגיות ההתחברות וטוקני האיפוס. נשמרים במסד כדי שלא יתחלפו בכל פריסה או הפעלה מחדש.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<CatalogAttribute> Attributes => Set<CatalogAttribute>();
    public DbSet<AttributeOption> AttributeOptions => Set<AttributeOption>();
    public DbSet<CategoryAttribute> CategoryAttributes => Set<CategoryAttribute>();
    public DbSet<ProductAttributeValue> ProductAttributeValues => Set<ProductAttributeValue>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<VariantAttributeValue> VariantAttributeValues => Set<VariantAttributeValue>();
    public DbSet<ProductPriceOption> ProductPriceOptions => Set<ProductPriceOption>();
    public DbSet<ProductAddon> ProductAddons => Set<ProductAddon>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<RelatedProduct> RelatedProducts => Set<RelatedProduct>();

    public DbSet<UserAddress> UserAddresses => Set<UserAddress>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<OrderRefundEntry> OrderRefunds => Set<OrderRefundEntry>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();

    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadStatusHistory> LeadStatusHistory => Set<LeadStatusHistory>();
    public DbSet<Banner> Banners => Set<Banner>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<ContentPage> ContentPages => Set<ContentPage>();
    public DbSet<AdminChangeLog> AdminChangeLogs => Set<AdminChangeLog>();
    public DbSet<UrlRedirect> UrlRedirects => Set<UrlRedirect>();
    public DbSet<EmailOutboxMessage> EmailOutbox => Set<EmailOutboxMessage>();

    /// <summary>בונה את המודל: Collation עברית, Sequence למספרי הזמנה, שמות טבלאות Identity וכל קובצי ה-Configuration.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // השוואה ומיון נכונים של טקסט בעברית.
        modelBuilder.UseCollation("Hebrew_CI_AS");

        // מספר הזמנה רץ, שמוקצה במסד ולא בקוד, כדי ששתי הזמנות במקביל לא יקבלו אותו מספר.
        modelBuilder.HasSequence<int>(OrderNumberSequence).StartsAt(FirstOrderNumber);

        // שמות קצרים לטבלאות של Identity במקום AspNet*.
        modelBuilder.Entity<AppRole>().ToTable("Roles");
        modelBuilder.Entity<IdentityUserRole<int>>().ToTable("UserRoles");
        modelBuilder.Entity<IdentityUserClaim<int>>().ToTable("UserClaims");
        modelBuilder.Entity<IdentityUserLogin<int>>().ToTable("UserLogins");
        modelBuilder.Entity<IdentityUserToken<int>>().ToTable("UserTokens");
        modelBuilder.Entity<IdentityRoleClaim<int>>().ToTable("RoleClaims");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    /// <summary>כללים לכל המודל: מחירים decimal(10,2), תאריכים ב-UTC, ו-Enums נשמרים כטקסט.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(10, 2);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<UtcDateTimeConverter>();

        StoreAsString<ProductStatus>(configurationBuilder);
        StoreAsString<SaleType>(configurationBuilder);
        StoreAsString<AttributeDataType>(configurationBuilder);
        StoreAsString<AttributeUsage>(configurationBuilder);
        StoreAsString<RelatedProductType>(configurationBuilder);
        StoreAsString<OrderStatus>(configurationBuilder);
        StoreAsString<PaymentTransactionStatus>(configurationBuilder);
        StoreAsString<PaymentSource>(configurationBuilder);
        StoreAsString<PaymentAttentionReason>(configurationBuilder);
        StoreAsString<CouponType>(configurationBuilder);
        StoreAsString<LeadType>(configurationBuilder);
        StoreAsString<LeadStatus>(configurationBuilder);
        StoreAsString<EmailStatus>(configurationBuilder);
    }

    /// <summary>ממלא CreatedAt ו-UpdatedAt ב-UTC ומעדכן את טקסט החיפוש של מוצרים ואת שם הפונה המנורמל, לפני השמירה.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyTimestamps();
        UpdateProductSearchText();
        UpdateLeadNormalizedName();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>ממלא CreatedAt ו-UpdatedAt ב-UTC ומעדכן את טקסט החיפוש של מוצרים ואת שם הפונה המנורמל, לפני השמירה.</summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyTimestamps();
        UpdateProductSearchText();
        UpdateLeadNormalizedName();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// ממלא CreatedAt ו-UpdatedAt ב-UTC: לישות חדשה את שניהם, ולישות שהשתנתה את UpdatedAt.
    /// רק כש-PreserveExplicitTimestamps פעיל (נתוני בדיקה) נשמרים תאריכים שכבר נקבעו, כדי ליצור היסטוריה.
    /// </summary>
    private void ApplyTimestamps()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AppUser>().Where(e => e.State == EntityState.Added))
        {
            entry.Entity.CreatedAt = Keep(entry.Entity.CreatedAt) ? entry.Entity.CreatedAt : now;
        }

        foreach (var entry in ChangeTracker.Entries<ITimestamped>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = Keep(entry.Entity.CreatedAt) ? entry.Entity.CreatedAt : now;
                entry.Entity.UpdatedAt = Keep(entry.Entity.UpdatedAt) ? entry.Entity.UpdatedAt : entry.Entity.CreatedAt;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
    }

    /// <summary>
    /// מחשב את SearchText של כל מוצר חדש או שהשתנה, כך שהחיפוש תמיד מעודכן ואי אפשר לשכוח לקרוא לזה (T-13).
    /// ExecuteUpdate עוקף את המנגנון הזה: שינוי של שם, מק"ט או שורת תיאור דרכו חייב לעדכן גם את SearchText.
    /// </summary>
    private void UpdateProductSearchText()
    {
        foreach (var entry in ChangeTracker.Entries<Product>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            entry.Entity.UpdateSearchText();
        }
    }

    /// <summary>
    /// מחשב את NormalizedName של כל פנייה חדשה או שהשתנתה (לחיפוש בניהול, D66), מכל מקום שיוצר פניות.
    /// ExecuteUpdate עוקף את המנגנון הזה: שינוי של שם דרכו חייב לעדכן גם את NormalizedName.
    /// </summary>
    private void UpdateLeadNormalizedName()
    {
        foreach (var entry in ChangeTracker.Entries<Lead>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            entry.Entity.NormalizedName = entry.Entity.Name.ToUpperInvariant();
        }
    }

    /// <summary>תאריך שנקבע מראש נשמר רק במצב נתוני בדיקה. בכל מצב אחר תאריך מבחוץ לא נכנס למסד.</summary>
    private bool Keep(DateTime value) => PreserveExplicitTimestamps && value != default;

    /// <summary>שומר Enum כטקסט באורך עד 30 תווים, גם בשדות שמאפשרים null.</summary>
    private static void StoreAsString<TEnum>(ModelConfigurationBuilder builder) where TEnum : struct, Enum
    {
        builder.Properties<TEnum>().HaveConversion<string>().HaveMaxLength(30);
        builder.Properties<TEnum?>().HaveConversion<string>().HaveMaxLength(30);
    }

    /// <summary>
    /// כותב תאריכים ב-UTC וקורא אותם עם Kind=Utc, כדי שההמרה לשעון ישראל בתצוגה תהיה נכונה (כלל ניידות 1).
    /// </summary>
    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
