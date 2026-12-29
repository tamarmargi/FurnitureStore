using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Http;
using Store.Api.Startup;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Orders;
using Store.BL.Results;
using Store.BL.Services.Cart;
using Store.BL.Services.Orders;

namespace Store.Api.Controllers;

/// <summary>
/// יצירת הזמנה מהקופה (F16, R5), חלון התשלום שלה, ועמוד מצב ההזמנה (F18). התשלום עצמו עובר בחלון של נדרים פלוס.
/// </summary>
[ApiController]
[Route("api/orders")]
public sealed class OrdersController(
    IOrderCommandService orderCommands,
    IOrderQueryService orderQuery,
    ICartCommandService cartCommands) : ControllerBase
{
    /// <summary>
    /// מצב ההזמנה לעמוד "ההזמנה בעיבוד" ואז "תודה" (F18), לפי הטוקן הסודי שבקישור (D15). הדפדפן שואל שוב כל עוד
    /// phase = Processing, ומפסיק ב-Paid או ב-Cancelled. 200 עם סיכום בלי פרטים אישיים, 404 כשאין הזמנה כזו או
    /// שהקישור ישן מ-30 יום. בלי Cache בשום שכבה (התשובה משתנה אחרי התשלום), ומוגבל במספר הבקשות לדקה.
    /// </summary>
    [HttpGet("{token:guid}/status")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [EnableRateLimiting(RateLimitingStartup.OrderStatusPolicy)]
    public async Task<ActionResult<OrderStatusDto>> GetStatus(Guid token, CancellationToken ct)
    {
        var status = await orderQuery.GetStatusAsync(token, ct);
        return status is null ? Problem(statusCode: StatusCodes.Status404NotFound, title: "ההזמנה לא נמצאה.") : Ok(status);
    }

    /// <summary>
    /// יוצר הזמנה ממתינה לתשלום מהסל של הלקוח, עם סכום נעול. 201 עם חלון התשלום (או בלעדיו כשנדרים פלוס לא זמינה), 400 לטופס לא תקין,
    /// 409 כשהסל ריק, כשיש בו שורה שאי אפשר לקנות, או כשהתאחד עכשיו עם פריטים מהחשבון (עם הסל ב-cart).
    /// הזמנה קודמת שממתינה לתשלום מאותו סל מתבטלת. מוגבל במספר הבקשות לדקה.
    /// </summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitingStartup.CheckoutPolicy)]
    [ProducesResponseType(typeof(CheckoutDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CreateOrderRequest request, CancellationToken ct)
    {
        var owner = await this.ResolveCartOwnerAsync(cartCommands, ct);
        switch (await orderCommands.CreateAsync(owner, request, ct))
        {
            case CreateOrderResult.Created c:
                return StatusCode(StatusCodes.Status201Created, c.Checkout);
            case CreateOrderResult.EmptyCart:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "הסל ריק.");
            case CreateOrderResult.CartNotReady n:
                return CartConflict("יש בסל פריט שאינו זמין. יש לעדכן את הסל לפני התשלום.", n.Cart);
            case CreateOrderResult.CartChanged c:
                return CartConflict("הסל עודכן עם פריטים שהיו שמורים בחשבון שלך. יש לבדוק את הסל ולשלוח שוב.", c.Cart);
            case CreateOrderResult.Conflict:
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "הסל עודכן בבקשה אחרת. נסו שוב.");
            default:
                throw new InvalidOperationException("Unhandled create order result.");
        }
    }

    /// <summary>
    /// חלון התשלום להזמנה שממתינה לתשלום (D82), לפי הטוקן שבקישור: כשהפתיחה בקופה נכשלה, או לחזרה לתשלום מעמוד
    /// ההזמנה. 200 עם כתובת החלון; 404 כשאין הזמנה כזו; 409 כשהיא כבר שולמה או בוטלה; 503 כשנדרים פלוס לא זמינה.
    /// </summary>
    [HttpPost("{token:guid}/payment")]
    [EnableRateLimiting(RateLimitingStartup.CheckoutPolicy)]
    public async Task<ActionResult<PaymentRequestDto>> OpenPayment(Guid token, CancellationToken ct) =>
        await orderCommands.OpenPaymentAsync(token, ct) switch
        {
            OpenPaymentResult.Opened opened => Ok(opened.Payment),
            OpenPaymentResult.NotFound => Problem(statusCode: StatusCodes.Status404NotFound, title: "ההזמנה לא נמצאה."),
            OpenPaymentResult.NotPending => Problem(statusCode: StatusCodes.Status409Conflict,
                title: "ההזמנה כבר לא ממתינה לתשלום."),
            OpenPaymentResult.Unavailable => Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "התשלום לא זמין כרגע. נסו שוב בעוד כמה דקות."),
            _ => throw new InvalidOperationException("Unhandled open payment result."),
        };

    /// <summary>409 בפורמט ProblemDetails, עם הסל המעודכן כשדה נוסף, כדי שהלקוח יראה מה השתנה.</summary>
    private ObjectResult CartConflict(string title, CartDto cart)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict, title);
        problem.Extensions["cart"] = cart;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
