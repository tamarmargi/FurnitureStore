using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Categories;
using Store.BL.Dtos.Products;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Categories;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ניהול עץ הקטגוריות (F27): העץ המלא, יצירה, עדכון והעברה, סדר, ומחיקה עם העברת המוצרים (D36). כל שמירה עם
/// RowVersion (409 עם המצב העדכני), ומנקה את ה-Cache של הקטלוג. למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin/categories")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminCategoriesController(
    IAdminCategoryQueryService categoryQuery,
    IAdminCategoryCommandService categoryCommands) : ControllerBase
{
    /// <summary>העץ המלא, כולל קטגוריות מוסתרות, עם מספר המוצרים בכל קטגוריה.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdminCategoryNodeDto>>> GetTree(CancellationToken ct) =>
        Ok(await categoryQuery.GetTreeAsync(ct));

    /// <summary>קטגוריה לעריכה. 200 או 404.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AdminCategoryDto>> Get(int id, CancellationToken ct)
    {
        var category = await categoryQuery.GetAsync(id, ct);
        return category is null ? CategoryNotFound() : Ok(category);
    }

    /// <summary>כתובת מוצעת מהשם (<c>?name=...&amp;parentId=...&amp;excludeId=...</c>), פנויה אצל אותו אב. 200.</summary>
    [HttpGet("slug")]
    public async Task<ActionResult<SlugSuggestionDto>> SuggestSlug([FromQuery] string? name, [FromQuery] int? parentId,
        [FromQuery] int? excludeId, CancellationToken ct) =>
        Ok(await categoryQuery.SuggestSlugAsync(name, parentId, excludeId, ct));

    /// <summary>יצירת קטגוריה. 201; 400; 422 כשהעומק עובר 3 או שהכתובת תפוסה.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(SaveCategoryRequest request, CancellationToken ct) =>
        await categoryCommands.CreateAsync(request, ct) switch
        {
            CategoryResult<AdminCategoryDto>.Success s => CreatedAtAction(nameof(Get), new { id = s.Value.Id }, s.Value),
            var other => ToActionResult(other),
        };

    /// <summary>עדכון קטגוריה, כולל העברה לאב אחר ושינוי כתובת. 200; 400; 404; 409 עם המצב העדכני; 422.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SaveCategoryRequest request, CancellationToken ct) =>
        ToActionResult(await categoryCommands.UpdateAsync(id, request, ct));

    /// <summary>
    /// מחיקה: <c>?rowVersion=...&amp;targetCategoryId=...</c>. היעד חובה כשיש בקטגוריה מוצרים, תתי-קטגוריות או קופונים.
    /// 204; 400; 404; 409 עם המצב העדכני; 422.
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] string? rowVersion, [FromQuery] int? targetCategoryId,
        CancellationToken ct) =>
        await categoryCommands.DeleteAsync(id, rowVersion, targetCategoryId, ct) switch
        {
            CategoryResult<AdminCategoryDto>.Success => NoContent(),
            var other => ToActionResult(other),
        };

    /// <summary>סדר חדש לתתי-הקטגוריות של אב אחד. 200 עם העץ; 400; 409 עם העץ העדכני כשהרשימה לא תואמת.</summary>
    [HttpPut("order")]
    public async Task<IActionResult> Reorder(ReorderCategoriesRequest request, CancellationToken ct) =>
        await categoryCommands.ReorderAsync(request, ct) switch
        {
            CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Success s => Ok(s.Value),
            CategoryResult<IReadOnlyList<AdminCategoryNodeDto>>.Conflict c => ConflictWithCurrent(c.Current),
            _ => throw new InvalidOperationException("Unhandled reorder result."),
        };

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult(CategoryResult<AdminCategoryDto> result) => result switch
    {
        CategoryResult<AdminCategoryDto>.Success s => Ok(s.Value),
        CategoryResult<AdminCategoryDto>.NotFound => CategoryNotFound(),
        CategoryResult<AdminCategoryDto>.Conflict c => ConflictWithCurrent(c.Current),
        CategoryResult<AdminCategoryDto>.Invalid i => Invalid(i.Field, i.Message),
        _ => throw new InvalidOperationException("Unhandled category result."),
    };

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult CategoryNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "הקטגוריה לא נמצאה.");

    /// <summary>422 בפורמט ProblemDetails, עם השדה שצריך לתקן (errors), כמו בשגיאות קלט.</summary>
    private ObjectResult Invalid(string field, string message)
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

    /// <summary>409 בפורמט ProblemDetails, עם המצב העדכני בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(object current)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status409Conflict,
            "הקטגוריות עודכנו בינתיים. אלה הנתונים העדכניים.");
        problem.Extensions["current"] = current;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
