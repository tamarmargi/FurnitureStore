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
    /// מגביל כל כתובת IP למספר בקשות בדקה (ברירת מחדל 10, מתוך RateLimiting:AuthPermitPerMinute).
    /// חריגה מחזירה 429 עם ProblemDetails. מאחורי Proxy צריך ForwardedHeaders כדי שה-IP יהיה של הלקוח (T-71).
    /// </summary>
    public static IServiceCollection AddStoreRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var permitPerMinute = configuration.GetValue("RateLimiting:AuthPermitPerMinute", 10);
        var searchPermitPerMinute = configuration.GetValue("RateLimiting:SearchPermitPerMinute", 120);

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
        });

        return services;
    }
}
