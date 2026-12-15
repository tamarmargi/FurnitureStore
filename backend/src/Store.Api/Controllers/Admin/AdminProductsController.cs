using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Services.Account;
using Store.BL.Services.Products;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// רשימת המוצרים בניהול ופעולות על כמה מוצרים יחד (F26, R8, R9, D38). למנהלת בלבד. עריכת מוצר אחד נבנית ב-T-42.
/// </summary>
[ApiController]
[Route("api/admin/products")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminProductsController(
    IAdminProductQueryService productQuery,
    IAdminProductCommandService productCommands) : ControllerBase
{
    /// <summary>רשימת מוצרים, כולל טיוטות ומוסתרים, מדופדפת. 200, או 400 לפרמטרים לא תקינים.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<AdminProductListItemDto>>> List(
        [FromQuery] AdminProductQueryParameters query, CancellationToken ct) =>
        Ok(await productQuery.ListAsync(query, ct));

    /// <summary>
    /// פעולה על עד 100 מוצרים: שינוי מחיר, מבצע, קטגוריה, הסתרה או הצגה, מחיקה. 200 עם תוצאה לכל מוצר (Partial
    /// Success), או 400 לבקשה לא תקינה.
    /// </summary>
    [HttpPost("bulk")]
    public async Task<ActionResult<BulkUpdateResultDto>> Bulk(BulkProductActionRequest request, CancellationToken ct) =>
        Ok(await productCommands.BulkAsync(request, Actor(), ct));

    /// <summary>מי ביצע את השינוי (F35): שם המשתמש של המנהלת. נשמר במסד בלבד, לא בלוג.</summary>
    private string Actor() =>
        User.Identity?.Name ?? $"admin:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";
}
