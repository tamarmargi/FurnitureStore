using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Content;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Content;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ניהול התוכן (F28): פרטי החנות, הפס העליון, באנרים ועמודי תוכן. כל שמירה עם RowVersion (409 עם המצב העדכני),
/// ומנקה את ה-Cache של האתר. למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/content")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminContentController(
    IContentQueryService contentQuery,
    IContentCommandService contentCommands) : ControllerBase
{
    /// <summary>פרטי החנות לעריכה.</summary>
    [HttpGet("store-details")]
    public async Task<ActionResult<StoreDetailsDto>> GetStoreDetails(CancellationToken ct) =>
        Ok(await contentQuery.GetStoreDetailsAsync(ct));

    /// <summary>שמירת פרטי החנות. 200; 400; 409 עם המצב העדכני.</summary>
    [HttpPut("store-details")]
    public async Task<IActionResult> UpdateStoreDetails(UpdateStoreDetailsRequest request, CancellationToken ct) =>
        ToActionResult(await contentCommands.UpdateStoreDetailsAsync(request, Actor(), ct), "פרטי החנות");

    /// <summary>הפס העליון לעריכה, כולל הודעות כבויות.</summary>
    [HttpGet("top-bar")]
    public async Task<ActionResult<TopBarDto>> GetTopBar(CancellationToken ct) =>
        Ok(await contentQuery.GetTopBarAsync(ct));

    /// <summary>שמירת כל הודעות הפס העליון. 200; 400; 409 עם המצב העדכני.</summary>
    [HttpPut("top-bar")]
    public async Task<IActionResult> UpdateTopBar(UpdateTopBarRequest request, CancellationToken ct) =>
        ToActionResult(await contentCommands.UpdateTopBarAsync(request, Actor(), ct), "הפס העליון");

    /// <summary>כל הבאנרים, כולל כבויים ומתוזמנים.</summary>
    [HttpGet("banners")]
    public async Task<ActionResult<IReadOnlyList<AdminBannerDto>>> ListBanners(CancellationToken ct) =>
        Ok(await contentQuery.ListBannersAsync(ct));

    /// <summary>באנר אחד. 200 או 404.</summary>
    [HttpGet("banners/{id:int}")]
    public async Task<ActionResult<AdminBannerDto>> GetBanner(int id, CancellationToken ct)
    {
        var banner = await contentQuery.GetBannerAsync(id, ct);
        return banner is null ? NotFoundProblem("הבאנר") : Ok(banner);
    }

    /// <summary>יצירת באנר. 201 עם הבאנר, או 400.</summary>
    [HttpPost("banners")]
    public async Task<ActionResult<AdminBannerDto>> CreateBanner(SaveBannerRequest request, CancellationToken ct)
    {
        var banner = await contentCommands.CreateBannerAsync(request, ct);
        return CreatedAtAction(nameof(GetBanner), new { id = banner.Id }, banner);
    }

    /// <summary>עדכון באנר. 200; 400; 404; 409 עם המצב העדכני.</summary>
    [HttpPut("banners/{id:int}")]
    public async Task<IActionResult> UpdateBanner(int id, SaveBannerRequest request, CancellationToken ct) =>
        ToActionResult(await contentCommands.UpdateBannerAsync(id, request, ct), "הבאנר");

    /// <summary>מחיקת באנר, עם ה-RowVersion שנטען (<c>?rowVersion=...</c>). 204; 400; 404; 409 עם המצב העדכני.</summary>
    [HttpDelete("banners/{id:int}")]
    public async Task<IActionResult> DeleteBanner(int id, [FromQuery] string? rowVersion, CancellationToken ct)
    {
        var result = await contentCommands.DeleteBannerAsync(id, rowVersion, ct);
        return result is ContentSaveResult<AdminBannerDto>.Success ? NoContent() : ToActionResult(result, "הבאנר");
    }

    /// <summary>חמשת עמודי התוכן, בלי התוכן עצמו.</summary>
    [HttpGet("pages")]
    public async Task<ActionResult<IReadOnlyList<AdminContentPageSummaryDto>>> ListPages(CancellationToken ct) =>
        Ok(await contentQuery.ListPagesAsync(ct));

    /// <summary>עמוד תוכן לעריכה. 200 או 404.</summary>
    [HttpGet("pages/{slug}")]
    public async Task<ActionResult<AdminContentPageDto>> GetPage(string slug, CancellationToken ct)
    {
        var page = slug.Length > 200 ? null : await contentQuery.GetAdminPageAsync(slug, ct);
        return page is null ? NotFoundProblem("העמוד") : Ok(page);
    }

    /// <summary>שמירת עמוד תוכן (ה-HTML מסונן בשרת). 200; 400; 404; 409 עם המצב העדכני.</summary>
    [HttpPut("pages/{slug}")]
    public async Task<IActionResult> UpdatePage(string slug, UpdateContentPageRequest request, CancellationToken ct) =>
        slug.Length > 200
            ? NotFoundProblem("העמוד")
            : ToActionResult(await contentCommands.UpdatePageAsync(slug, request, Actor(), ct), "העמוד");

    /// <summary>ממפה את תוצאת השמירה לקוד HTTP.</summary>
    private IActionResult ToActionResult<T>(ContentSaveResult<T> result, string what) => result switch
    {
        ContentSaveResult<T>.Success s => Ok(s.Value),
        ContentSaveResult<T>.NotFound => NotFoundProblem(what),
        ContentSaveResult<T>.Conflict c => ConflictWithCurrent(c.Current),
        _ => throw new InvalidOperationException("Unhandled content save result."),
    };

    /// <summary>מי שמר (F35): שם המשתמש של המנהלת. נשמר במסד בלבד, לא בלוג.</summary>
    private string Actor() =>
        User.Identity?.Name ?? $"admin:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult NotFoundProblem(string what) =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: $"{what} לא נמצא.");

    /// <summary>409 בפורמט ProblemDetails, עם המצב העדכני בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(object? current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "הנתונים עודכנו בינתיים. אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
