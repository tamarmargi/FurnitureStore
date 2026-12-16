using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Store.Api.Startup;

public static class RateLimitingStartup
{
    /// <summary>Policy לטפסי התחברות, הרשמה ואיפוס סיסמה: מגביל ניחוש סיסמאות ושליחת מיילים בכמות.</summary>
    public const string AuthPolicy = "auth";

    /// <summary>Policy להשלמה האוטומטית של החיפוש, שנקראת בכל הקלדה: מגבילה סריקה אוטומטית של הקטלוג.</summary>
    public const string SearchPolicy = "search";

    /// <summary>
    /// Policy לפעולות כתיבה בסל: מגבילה ניחוש של כמות המלאי דרך ניסיונות חוזרים של שינוי כמות (409 מול 200).
    /// </summary>
    public const string CartPolicy = "cart";

    /// <summary>Policy להזנת קוד קופון: מגבילה ניחוש קודים (ברירת מחדל 10 בדקה לכל IP).</summary>
    public const string CouponPolicy = "coupon";

    /// <summary>Policy ליצירת הזמנה: מונעת יצירה המונית של הזמנות ממתינות (ברירת מחדל 10 בדקה).</summary>
    public const string CheckoutPolicy = "checkout";

    /// <summary>Policy ל-callback של התשלום: פתוח לכולם, ולכן מוגבל כדי שלא יציף את נדרים פלוס ואת המסד.</summary>
    public const string PaymentCallbackPolicy = "payment-callback";

    /// <summary>Policy לעמוד מצב ההזמנה, שהדפדפן שואל שוב ושוב עד שהתשלום מאושר.</summary>
    public const string OrderStatusPolicy = "order-status";

    /// <summary>Policy לטפסי הפניות: מונעת הצפה של המסד ושל תיבת המייל של החנות (ברירת מחדל 5 בדקה).</summary>
    public const string LeadsPolicy = "leads";

    /// <summary>
    /// מגביל כל כתובת IP למספר בקשות בדקה (ברירת מחדל 10, מתוך RateLimiting:AuthPermitPerMinute).
    /// חריגה מחזירה 429 עם ProblemDetails. מאחורי Proxy צריך ForwardedHeaders כדי שה-IP יהיה של הלקוח (T-71).
    /// </summary>
    public static IServiceCollection AddStoreRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var permitPerMinute = configuration.GetValue("RateLimiting:AuthPermitPerMinute", 10);
        var searchPermitPerMinute = configuration.GetValue("RateLimiting:SearchPermitPerMinute", 120);
        var cartPermitPerMinute = configuration.GetValue("RateLimiting:CartPermitPerMinute", 60);
        var checkoutPermitPerMinute = configuration.GetValue("RateLimiting:CheckoutPermitPerMinute", 10);
        var couponPermitPerMinute = configuration.GetValue("RateLimiting:CouponPermitPerMinute", 10);
        var paymentCallbackPermitPerMinute = configuration.GetValue("RateLimiting:PaymentCallbackPermitPerMinute", 120);
        var orderStatusPermitPerMinute = configuration.GetValue("RateLimiting:OrderStatusPermitPerMinute", 60);
        var leadsPermitPerMinute = configuration.GetValue("RateLimiting:LeadsPermitPerMinute", 5);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, ct) =>
            {
                var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problems.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "יותר מדי ניסיונות. נסו שוב בעוד דקה.",
                    },
                });
            };

            options.AddPolicy(AuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(SearchPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = searchPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(CartPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = cartPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(CouponPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = couponPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(CheckoutPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = checkoutPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(PaymentCallbackPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = paymentCallbackPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(OrderStatusPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = orderStatusPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(LeadsPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = leadsPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

        return services;
    }
}
