using Store.BL.Domain;

namespace Store.Api.Http;

/// <summary>
/// עוגיית סל האורח: רק טוקן אקראי (GUID), בלי שום פרט אישי. HttpOnly ו-SameSite=Strict כמו עוגיית ההתחברות,
/// ו-Secure בכל סביבה אמיתית. תקפה 30 יום מהשינוי האחרון בסל, כמו הסל עצמו.
/// </summary>
public static class CartCookie
{
    public const string Name = "store.cart";

    /// <summary>הטוקן מהעוגייה, או null כשאין עוגייה או שהערך לא תקין.</summary>
    public static Guid? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name, out var value) && Guid.TryParse(value, out var token) ? token : null;

    /// <summary>כותב (או מחדש ל-30 יום) את העוגייה עם הטוקן של סל האורח.</summary>
    public static void Write(HttpContext context, Guid token, IHostEnvironment environment) =>
        context.Response.Cookies.Append(Name, token.ToString(), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Strict,
            Secure = !(environment.IsDevelopment() || environment.IsEnvironment("Testing")) || context.Request.IsHttps,
            MaxAge = CartLimits.GuestCartLifetime,
            IsEssential = true,
        });

    /// <summary>מוחק את העוגייה (אחרי שסל האורח אוחד עם הסל של המשתמש).</summary>
    public static void Delete(HttpContext context) => context.Response.Cookies.Delete(Name);
}
