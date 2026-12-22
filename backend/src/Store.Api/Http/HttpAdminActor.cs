using System.Security.Claims;
using Store.BL.Services.ChangeLog;

namespace Store.Api.Http;

/// <summary>
/// The signed-in admin for the change log (R7, D70): the user name from the request's cookie, like the controllers'
/// Actor(). Saved in the database only, never logged.
/// </summary>
public sealed class HttpAdminActor(IHttpContextAccessor http) : IAdminActor
{
    /// <summary>שם המשתמש, או admin:{id} כשאין שם; ריק מחוץ לבקשה.</summary>
    public string Name
    {
        get
        {
            var user = http.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return "";
            }

            return user.Identity.Name ?? $"admin:{user.FindFirstValue(ClaimTypes.NameIdentifier)}";
        }
    }
}
