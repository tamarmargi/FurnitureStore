using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Http;
using Store.Api.Startup;
using Store.BL.Dtos.Cart;
using Store.BL.Results;
using Store.BL.Services.Cart;

namespace Store.Api.Controllers;

/// <summary>
/// הסל (R4, F14, F15): לאורח לפי עוגיית store.cart, ולמשתמש מחובר לפי החשבון. המחירים מחושבים בשרת בכל קריאה.
/// כשמשתמש מחובר שולח גם עוגיית אורח, סל האורח מאוחד לסל שלו לפני הפעולה, והעוגייה נמחקת.
/// </summary>
[ApiController]
[Route("api/cart")]
public sealed class CartController(
    ICartQueryService cartQuery,
    ICartCommandService cartCommands,
    IHostEnvironment environment) : ControllerBase
{
    /// <summary>הסל עם המחירים העדכניים. 200 עם סל ריק כשאין סל.</summary>
    [HttpGet]
    public async Task<ActionResult<CartDto>> Get(CancellationToken ct) =>
        Ok(await cartQuery.GetAsync(await ResolveOwnerAsync(ct), ct));

    /// <summary>מרוקן את הסל. 200 עם סל ריק.</summary>
    [HttpDelete]
    public async Task<ActionResult<CartDto>> Clear(CancellationToken ct) =>
        Ok(await cartCommands.ClearAsync(await ResolveOwnerAsync(ct), ct));

    /// <summary>
    /// הוספה לסל. 200 עם הסל, 400 לבחירות לא תקינות, 404 למוצר שאינו זמין, 409 כשהכמות לא זמינה במלאי.
    /// </summary>
    [HttpPost("items")]
    [EnableRateLimiting(RateLimitingStartup.CartPolicy)]
    public async Task<ActionResult<CartDto>> AddItem(AddCartItemRequest request, CancellationToken ct) =>
        ToActionResult(await cartCommands.AddItemAsync(await ResolveOwnerAsync(ct), request, ct));

    /// <summary>שינוי כמות. 200 עם הסל, 400 לכמות לא תקינה, 404 לשורה או מוצר שלא נמצאו, 409 למלאי.</summary>
    [HttpPatch("items/{id:int}")]
    [EnableRateLimiting(RateLimitingStartup.CartPolicy)]
    public async Task<ActionResult<CartDto>> UpdateItem(int id, UpdateCartItemRequest request, CancellationToken ct) =>
        ToActionResult(await cartCommands.UpdateQuantityAsync(await ResolveOwnerAsync(ct), id, request, ct));

    /// <summary>הסרת שורה. 200 עם הסל, 404 כשהשורה לא בסל של הלקוח.</summary>
    [HttpDelete("items/{id:int}")]
    [EnableRateLimiting(RateLimitingStartup.CartPolicy)]
    public async Task<ActionResult<CartDto>> RemoveItem(int id, CancellationToken ct) =>
        ToActionResult(await cartCommands.RemoveItemAsync(await ResolveOwnerAsync(ct), id, ct));

    /// <summary>
    /// מי הבעלים של הסל: משתמש מחובר, או אורח לפי העוגייה. משתמש מחובר עם עוגיית אורח: איחוד הסלים ומחיקת העוגייה
    /// (כך האיחוד קורה בקריאה הראשונה לסל אחרי ההתחברות, מכל דרך התחברות).
    /// </summary>
    private async Task<CartOwner> ResolveOwnerAsync(CancellationToken ct)
    {
        var guestToken = CartCookie.Read(Request);
        if (User.Identity?.IsAuthenticated != true
            || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return new CartOwner(null, guestToken);
        }

        if (guestToken is { } token)
        {
            await cartCommands.MergeGuestCartAsync(userId, token, ct);
            CartCookie.Delete(HttpContext);
        }

        return new CartOwner(userId, null);
    }

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP, ומחדש את עוגיית האורח אחרי שינוי.</summary>
    private ActionResult<CartDto> ToActionResult(CartCommandResult result)
    {
        switch (result)
        {
            case CartCommandResult.Success s:
                if (s.GuestToken is { } token)
                {
                    CartCookie.Write(HttpContext, token, environment);
                }

                return Ok(s.Cart);
            case CartCommandResult.ProductUnavailable:
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "המוצר אינו זמין.");
            case CartCommandResult.ItemNotFound:
                return Problem(statusCode: StatusCodes.Status404NotFound, title: "הפריט לא נמצא בסל.");
            case CartCommandResult.Conflict:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "הסל עודכן בבקשה אחרת. נסו שוב.");
            case CartCommandResult.OutOfStock:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "הכמות המבוקשת אינה זמינה במלאי.");
            default:
                throw new InvalidOperationException("Unhandled cart result.");
        }
    }
}
