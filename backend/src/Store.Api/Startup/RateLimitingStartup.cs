using System.Net;
using System.Net.Sockets;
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
        var globalPermitPerMinute = configuration.GetValue("RateLimiting:GlobalPermitPerMinute", 300);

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

            // מגבלה כללית לכל ה-API (D43), מעבר למגבלות של כל פעולה: עוצרת סריקה אוטומטית של הקטלוג. ה-callback של נדרים
            // פלוס (מגבלה משלו) ובדיקת הבריאות לא נספרים, כדי שעומס של לקוחות לא יחסום תשלום או ניטור.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                IsExemptFromGlobalLimit(context.Request.Path)
                    ? RateLimitPartition.GetNoLimiter("exempt")
                    : RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = globalPermitPerMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                    }));

            options.AddPolicy(AuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(SearchPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = searchPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(CartPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = cartPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(CouponPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = couponPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(CheckoutPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = checkoutPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(PaymentCallbackPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = paymentCallbackPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(OrderStatusPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = orderStatusPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            options.AddPolicy(LeadsPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = leadsPermitPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
        });

        return services;
    }

    /// <summary>
    /// המפתח של הלקוח למגבלות (D43): כתובת IPv4 כמו שהיא; ב-IPv6 הרשת (64 הביטים הראשונים), כי ספק נותן ללקוח אחד רשת
    /// שלמה, ומי שמחליף כתובת בתוכה היה עוקף את המגבלה. מאחורי Proxy זו הכתובת מ-X-Forwarded-For (ForwardedHeaders).
    /// </summary>
    public static string ClientKey(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    /// <summary>
    /// נתיבים שלא נספרים במגבלה הכללית: ה-callback של התשלום, בדיקת הבריאות, והתמונות ב-/media (עמוד קטגוריה אחד טוען
    /// עשרות תמונות; בשרת האמיתי הן מגיעות מה-CDN ולא מה-API).
    /// </summary>
    private static bool IsExemptFromGlobalLimit(PathString path) =>
        path.StartsWithSegments("/api/payments/nedarim/callback", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/health", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/media", StringComparison.OrdinalIgnoreCase);
}
