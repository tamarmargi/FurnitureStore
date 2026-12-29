using System.Globalization;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Store.BL.Caching;
using Store.BL.Services.Account;
using Store.BL.Services.Attributes;
using Store.BL.Services.Admin;
using Store.BL.Services.Cart;
using Store.BL.Services.Catalog;
using Store.BL.Services.Categories;
using Store.BL.Services.Content;
using Store.BL.Services.Email;
using Store.BL.Services.Leads;
using Store.BL.Services.Maintenance;
using Store.BL.Services.Orders;
using Store.BL.Services.Payments;
using Store.BL.Services.Products;
using Store.DAL;
using Store.DAL.Entities;

namespace Store.BL;

public static class DependencyInjection
{
    /// <summary>רושם את שכבת הלוגיקה: Identity עם כללי הסיסמה והנעילה, ה-Validators והשירותים.</summary>
    public static IServiceCollection AddBl(this IServiceCollection services)
    {
        // הודעות ברירת המחדל של FluentValidation בעברית, למקרה שלכלל אין הודעה משלו.
        ValidatorOptions.Global.LanguageManager.Culture = new CultureInfo("he");
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        services.AddIdentityCore<AppUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // שם המשתמש הוא המייל, ולכן כל תו שמייל תקין יכול להכיל מותר (למשל גרש: o'brien@...).
                options.User.AllowedUserNameCharacters = null!;

                // סיסמה של 8 תווים עם ספרה: מספיק חזקה, בלי דרישות שמרגיזות לקוחות.
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                // נעילה ל-15 דקות אחרי 5 ניסיונות כושלים (סיסמה או קוד אימות).
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddRoles<AppRole>()
            .AddDalIdentityStores()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        // קישור איפוס סיסמה תקף לשעתיים (ברירת המחדל של Identity היא יום).
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(2));

        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IAdminUserService, AdminUserService>();
        services.AddScoped<IAccountProfileService, AccountProfileService>();
        services.AddSingleton<IEmailChangeThrottle>(_ => new EmailChangeThrottle(TimeProvider.System));
        services.AddSingleton<ILoginAttemptTracker>(_ => new LoginAttemptTracker(TimeProvider.System));
        services.AddScoped<IdentitySeeder>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        services.AddScoped<IEmailOutboxProcessor, EmailOutboxProcessor>();
        services.AddScoped<IDatabaseMaintenance, DatabaseMaintenance>();

        // Cache בזיכרון לשרת אחד (D8). ה-Singleton שומר את מספר הגרסה של ה-Cache לכל הבקשות.
        services.AddMemoryCache();
        services.AddOptions<CacheOptions>();
        services.AddSingleton<ICatalogCache, MemoryCatalogCache>();
        services.AddSingleton<IDashboardCache, MemoryDashboardCache>();
        services.AddSingleton<IContentCache, MemoryContentCache>();
        services.AddScoped<IDashboardQueryService, DashboardQueryService>();
        services.AddScoped<ILeadCommandService, LeadCommandService>();
        services.AddScoped<IAdminLeadQueryService, AdminLeadQueryService>();
        services.AddScoped<Services.ChangeLog.IChangeRecorder, Services.ChangeLog.ChangeRecorder>();
        services.AddScoped<Services.ChangeLog.IChangeLogQueryService, Services.ChangeLog.ChangeLogQueryService>();
        services.AddScoped<IAdminLeadCommandService, AdminLeadCommandService>();
        services.AddScoped<ICatalogQueryService, CatalogQueryService>();
        services.AddScoped<ISitemapService, SitemapService>();
        services.AddScoped<ICartQueryService, CartQueryService>();
        services.AddScoped<ICartCommandService, CartCommandService>();
        services.AddScoped<IOrderCommandService, OrderCommandService>();
        services.AddScoped<IOrderQueryService, OrderQueryService>();
        services.AddScoped<IAdminOrderQueryService, AdminOrderQueryService>();
        services.AddScoped<IAdminOrderCommandService, AdminOrderCommandService>();
        services.AddScoped<IAdminPaymentQueryService, AdminPaymentQueryService>();
        services.AddScoped<IAdminPaymentCommandService, AdminPaymentCommandService>();
        services.AddScoped<IContentQueryService, ContentQueryService>();
        services.AddScoped<IContentCommandService, ContentCommandService>();
        services.AddScoped<IAdminCategoryQueryService, AdminCategoryQueryService>();
        services.AddScoped<IAdminCategoryCommandService, AdminCategoryCommandService>();
        services.AddScoped<IAttributeQueryService, AttributeQueryService>();
        services.AddScoped<IAttributeCommandService, AttributeCommandService>();
        services.AddScoped<ICategoryAttributeCommandService, CategoryAttributeCommandService>();
        services.AddScoped<IAdminProductQueryService, AdminProductQueryService>();
        services.AddScoped<IAdminProductCommandService, AdminProductCommandService>();
        services.AddScoped<IAdminProductEditService, AdminProductEditService>();
        services.AddScoped<Services.Images.IImageUploadService, Services.Images.ImageUploadService>();
        services.AddScoped<Services.Coupons.IAdminCouponQueryService, Services.Coupons.AdminCouponQueryService>();
        services.AddScoped<Services.Coupons.IAdminCouponCommandService, Services.Coupons.AdminCouponCommandService>();
        services.AddScoped<IPaymentCallbackService, PaymentCallbackService>();
        services.AddScoped<IPaymentReconciliationService, PaymentReconciliationService>();
        services.AddOptions<NedarimPaymentOptions>();

        return services;
    }
}
