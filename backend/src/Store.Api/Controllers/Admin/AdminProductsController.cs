using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Products;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ניהול מוצרים (F26, R6, R7, R8, R9, D38, D39): רשימה, פעולות על כמה מוצרים יחד, וטופס העריכה של מוצר אחד (יצירה,
/// עדכון, שכפול, מחיקה, יומן ושחזור). כל שמירה עם RowVersion (409 עם המצב העדכני). למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/products")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminProductsController(
    IAdminProductQueryService productQuery,
    IAdminProductCommandService productCommands,
    IAdminProductEditService productEdits) : ControllerBase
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

    /// <summary>מוצר לטופס העריכה. 200 או 404.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminProductDto>> Get(int id, CancellationToken ct)
    {
        var product = await productQuery.GetAsync(id, ct);
        return product is null ? ProductNotFound() : Ok(product);
    }

    /// <summary>יצירת מוצר (טיוטה או מפורסם). 201; 400; 422 כשמק"ט או כתובת תפוסים, או ששדה חובה לפרסום חסר.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(SaveProductRequest request, CancellationToken ct) =>
        Created(await productEdits.CreateAsync(request, Actor(), ct));

    /// <summary>עדכון מהטופס. 200; 400; 404; 409 עם המצב העדכני; 422.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SaveProductRequest request, CancellationToken ct) =>
        ToActionResult(await productEdits.UpdateAsync(id, request, Actor(), ct));

    /// <summary>מחיקה קבועה: <c>?rowVersion=...</c>. 204; 400; 404; 409 עם המצב העדכני.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] string? rowVersion, CancellationToken ct) =>
        await productEdits.DeleteAsync(id, rowVersion, Actor(), ct) switch
        {
            ProductResult<AdminProductDto?>.Success => NoContent(),
            ProductResult<AdminProductDto?>.NotFound => ProductNotFound(),
            ProductResult<AdminProductDto?>.Conflict c => ConflictWithCurrent(c.Current!),
            _ => throw new InvalidOperationException("Unhandled delete result."),
        };

    /// <summary>שכפול לטיוטה חדשה. 201 עם העותק; 404; 422.</summary>
    [HttpPost("{id:int}/duplicate")]
    public async Task<IActionResult> Duplicate(int id, CancellationToken ct) =>
        Created(await productEdits.DuplicateAsync(id, Actor(), ct));

    /// <summary>יומן השינויים של המוצר ב-90 הימים האחרונים. 200 או 404.</summary>
    [HttpGet("{id:int}/history")]
    public async Task<ActionResult<IReadOnlyList<ProductHistoryEntryDto>>> History(int id, CancellationToken ct)
    {
        var history = await productQuery.GetHistoryAsync(id, ct);
        return history is null ? ProductNotFound() : Ok(history);
    }

    /// <summary>שחזור גרסה מהיומן (הכול חוץ ממלאי וסטטוס). 200; 400; 404; 409 עם המצב העדכני; 422.</summary>
    [HttpPost("{id:int}/history/{entryId:long}/restore")]
    public async Task<IActionResult> Restore(int id, long entryId, RestoreProductRequest request, CancellationToken ct) =>
        ToActionResult(await productEdits.RestoreAsync(id, entryId, request, Actor(), ct));

    /// <summary>כתובת מוצעת מהשם (<c>?name=...&amp;excludeId=...</c>). 200.</summary>
    [HttpGet("slug")]
    public async Task<ActionResult<SlugSuggestionDto>> SuggestSlug([FromQuery] string? name, [FromQuery] int? excludeId,
        CancellationToken ct) =>
        Ok(await productQuery.SuggestSlugAsync(name, excludeId, ct));

    /// <summary>"צור את כל השילובים": השילובים עם מק"ט מוצע. 200 או 400.</summary>
    [HttpPost("variant-combinations")]
    public async Task<ActionResult<IReadOnlyList<VariantCombinationDto>>> VariantCombinations(VariantCombinationsRequest request,
        CancellationToken ct) =>
        Ok(await productQuery.GetVariantCombinationsAsync(request, ct));

    /// <summary>201 עם המוצר החדש, או הקוד המתאים לשאר התוצאות.</summary>
    private IActionResult Created(ProductResult<AdminProductDto> result) => result switch
    {
        ProductResult<AdminProductDto>.Success s => CreatedAtAction(nameof(Get), new { id = s.Value.Id }, s.Value),
        var other => ToActionResult(other),
    };

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult(ProductResult<AdminProductDto> result) => result switch
    {
        ProductResult<AdminProductDto>.Success s => Ok(s.Value),
        ProductResult<AdminProductDto>.NotFound => ProductNotFound(),
        ProductResult<AdminProductDto>.Conflict c => ConflictWithCurrent(c.Current),
        ProductResult<AdminProductDto>.Invalid i => Invalid(i.Field, i.Message),
        _ => throw new InvalidOperationException("Unhandled product result."),
    };

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult ProductNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "המוצר לא נמצא.");

    /// <summary>422 בפורמט ProblemDetails, עם השדה שצריך לתקן (errors), כמו בשגיאות קלט.</summary>
    private static ObjectResult Invalid(string field, string message)
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Title = message,
        };
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status422UnprocessableEntity,
            ContentTypes = { "application/problem+json" },
        };
    }

    /// <summary>409 בפורמט ProblemDetails, עם המצב העדכני של המוצר בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(AdminProductDto current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "המוצר עודכן בינתיים (גם מלאי שירד בהזמנה). אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }

    /// <summary>מי ביצע את השינוי (F35): שם המשתמש של המנהלת. נשמר במסד בלבד, לא בלוג.</summary>
    private string Actor() =>
        User.Identity?.Name ?? $"admin:{User.FindFirstValue(ClaimTypes.NameIdentifier)}";
}
