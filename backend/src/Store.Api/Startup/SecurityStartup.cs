using Microsoft.AspNetCore.HttpOverrides;

namespace Store.Api.Startup;

/// <summary>
/// הקשחת ה-HTTP של ה-API (T-54, D43): כותרות אבטחה בכל תשובה, HSTS מחוץ לפיתוח, ו-ForwardedHeaders רק מ-Proxy מוכר,
/// כדי שכתובת ה-IP של הלקוח (למגבלות ול-Turnstile) לא תהיה ניתנת לזיוף.
/// </summary>
public static class SecurityStartup
{
    /// <summary>
    /// ה-Proxy שלפני ה-API (Load Balancer או CloudFront, T-71) מגדיר את הרשתות שלו ב-ReverseProxy:KnownNetworks (למשל
    /// 10.0.0.0/16). רק ממנו מתקבלות הכותרות X-Forwarded-For ו-X-Forwarded-Proto. בלי הגדרה, אף כותרת לא מתקבלת.
    /// </summary>
    public static IServiceCollection AddStoreSecurity(this IServiceCollection services, IConfiguration configuration)
    {
        var networks = KnownNetworks(configuration);
        var forwardLimit = configuration.GetValue("ReverseProxy:ForwardLimit", 1);
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            // כמה Proxies יש בשרשרת (למשל CloudFront ואחריו Load Balancer = 2), כדי לקחת את הכתובת של הלקוח ולא של ה-Proxy.
            options.ForwardLimit = forwardLimit;
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
            foreach (var network in networks)
            {
                options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(network.BaseAddress, network.PrefixLength));
            }
        });

        return services;
    }

    /// <summary>
    /// הרשתות מ-ReverseProxy:KnownNetworks: רשימה (KnownNetworks__0) או ערך אחד מופרד בפסיקים (KnownNetworks=a/16,b/24).
    /// ערך לא תקין עוצר את העלייה עם הודעה ברורה, כדי שטעות בהגדרה לא תשאיר את כל הלקוחות עם הכתובת של ה-Proxy.
    /// </summary>
    public static IReadOnlyList<System.Net.IPNetwork> KnownNetworks(IConfiguration configuration)
    {
        var section = configuration.GetSection("ReverseProxy:KnownNetworks");
        var values = section.Get<string[]>() ?? (section.Value is { } single ? single.Split(',') : []);
        return values
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .Select(v => System.Net.IPNetwork.TryParse(v, out var network)
                ? network
                : throw new InvalidOperationException($"ReverseProxy:KnownNetworks has an invalid network '{v}' (expected CIDR, e.g. 10.0.0.0/16)."))
            .ToList();
    }

    /// <summary>
    /// בתחילת הצינור: הכותרות מה-Proxy (אם הוגדר), HSTS מחוץ לפיתוח ובדיקות, וכותרות האבטחה. ה-API מחזיר רק JSON ותמונות,
    /// ולכן ה-CSP חוסם הכול (default-src 'none'): גם אם תשובה תיפתח בדפדפן, שום סקריפט או מסגרת לא ירוצו בה. האתר
    /// עצמו (Angular SSR) מגדיר CSP משלו.
    /// </summary>
    public static WebApplication UseStoreSecurity(this WebApplication app)
    {
        app.UseForwardedHeaders();
        var hsts = !app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing");

        // ב-OnStarting ולא מיד: טיפול השגיאות מנקה את הכותרות לפני שהוא כותב את ה-ProblemDetails. HSTS (שנה) רק ב-https
        // ומחוץ לפיתוח.
        app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                if (hsts && context.Request.IsHttps)
                {
                    headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
                }

                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "no-referrer";
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            });
            return next(context);
        });

        return app;
    }
}
