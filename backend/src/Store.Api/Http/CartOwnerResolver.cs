using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Services.Cart;

namespace Store.Api.Http;

/// <summary>מי הבעלים של הסל בבקשה הנוכחית. משותף לסל ולקופה, כדי ששניהם יראו בדיוק אותו סל.</summary>
public static class CartOwnerResolver
{
    /// <summary>
    /// משתמש מחובר, או אורח לפי העוגייה. משתמש מחובר עם עוגיית אורח: איחוד הסלים ומחיקת העוגייה
    /// (כך האיחוד קורה בקריאה הראשונה אחרי ההתחברות, מכל דרך התחברות).
    /// </summary>
    public static async Task<CartOwner> ResolveCartOwnerAsync(this ControllerBase controller, ICartCommandService cartCommands,
        CancellationToken ct)
    {
        var guestToken = CartCookie.Read(controller.Request);
        var user = controller.User;
        if (user.Identity?.IsAuthenticated != true
            || !int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return new CartOwner(null, guestToken);
        }

        var merged = false;
        if (guestToken is { } token)
        {
            merged = await cartCommands.MergeGuestCartAsync(userId, token, ct);
            CartCookie.Delete(controller.HttpContext);
        }

        return new CartOwner(userId, null, merged);
    }
}
