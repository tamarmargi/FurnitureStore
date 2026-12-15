using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Attributes;
using Store.BL.Results;
using Store.BL.Services.Account;
using Store.BL.Services.Attributes;

namespace Store.Api.Controllers.Admin;

/// <summary>
/// ספריית המאפיינים (F03, F07, F27, D37): רשימה, מאפיין עם הערכים, יצירה, עדכון ומחיקה, המאפיינים של קטגוריה (עם
/// ירושה), והשדות של טופס המוצר. כל שמירה עם RowVersion (409 עם המצב העדכני). למנהלת בלבד.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminAttributesController(
    IAttributeQueryService attributeQuery,
    IAttributeCommandService attributeCommands,
    ICategoryAttributeCommandService categoryAttributeCommands) : ControllerBase
{
    /// <summary>כל המאפיינים, עם מספר הערכים, הקטגוריות והמוצרים.</summary>
    [HttpGet("attributes")]
    public async Task<ActionResult<IReadOnlyList<AdminAttributeListItemDto>>> List(CancellationToken ct) =>
        Ok(await attributeQuery.ListAsync(ct));

    /// <summary>מאפיין לעריכה. 200 או 404.</summary>
    [HttpGet("attributes/{id:int}")]
    public async Task<ActionResult<AdminAttributeDto>> Get(int id, CancellationToken ct)
    {
        var attribute = await attributeQuery.GetAsync(id, ct);
        return attribute is null ? NotFoundProblem("המאפיין לא נמצא.") : Ok(attribute);
    }

    /// <summary>יצירת מאפיין עם הערכים שלו. 201; 400; 422 כשהקוד תפוס.</summary>
    [HttpPost("attributes")]
    public async Task<IActionResult> Create(SaveAttributeRequest request, CancellationToken ct) =>
        await attributeCommands.CreateAsync(request, ct) switch
        {
            AttributeResult<AdminAttributeDto>.Success s => CreatedAtAction(nameof(Get), new { id = s.Value.Id }, s.Value),
            var other => ToActionResult(other, "המאפיין לא נמצא."),
        };

    /// <summary>עדכון מאפיין וכל הערכים שלו. 200; 400; 404; 409 עם המצב העדכני; 422.</summary>
    [HttpPut("attributes/{id:int}")]
    public async Task<IActionResult> Update(int id, SaveAttributeRequest request, CancellationToken ct) =>
        ToActionResult(await attributeCommands.UpdateAsync(id, request, ct), "המאפיין לא נמצא.");

    /// <summary>מחיקת מאפיין שאף מוצר לא משתמש בו (<c>?rowVersion=...</c>). 204; 400; 404; 409; 422 כשבשימוש.</summary>
    [HttpDelete("attributes/{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery] string? rowVersion, CancellationToken ct) =>
        await attributeCommands.DeleteAsync(id, rowVersion, ct) switch
        {
            AttributeResult<AdminAttributeDto>.Success => NoContent(),
            var other => ToActionResult(other, "המאפיין לא נמצא."),
        };

    /// <summary>
    /// השדות של טופס המוצר לפי הקטגוריות שלו: <c>?categoryId=12&amp;categoryId=40</c> (הראשונה = הראשית). 200; 400 בלי
    /// קטגוריה; 404 כשקטגוריה לא קיימת.
    /// </summary>
    [HttpGet("attributes/product-form")]
    public async Task<ActionResult<ProductFormDto>> ProductForm([FromQuery] List<int> categoryId, CancellationToken ct)
    {
        if (categoryId.Count is 0 or > 20)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "יש לבחור בין 1 ל-20 קטגוריות.");
        }

        var form = await attributeQuery.GetProductFormAsync(categoryId, ct);
        return form is null ? NotFoundProblem("אחת הקטגוריות לא נמצאה.") : Ok(form);
    }

    /// <summary>המאפיינים של קטגוריה: עוברים בירושה מהאבות, ושלה. 200 או 404.</summary>
    [HttpGet("categories/{categoryId:int}/attributes")]
    public async Task<ActionResult<CategoryAttributesDto>> GetCategoryAttributes(int categoryId, CancellationToken ct)
    {
        var result = await attributeQuery.GetCategoryAttributesAsync(categoryId, ct);
        return result is null ? NotFoundProblem("הקטגוריה לא נמצאה.") : Ok(result);
    }

    /// <summary>שמירת כל המאפיינים של קטגוריה, לפי הסדר. 200; 400; 404; 409 עם המצב העדכני; 422.</summary>
    [HttpPut("categories/{categoryId:int}/attributes")]
    public async Task<IActionResult> UpdateCategoryAttributes(int categoryId, UpdateCategoryAttributesRequest request,
        CancellationToken ct) =>
        ToActionResult(await categoryAttributeCommands.UpdateAsync(categoryId, request, ct), "הקטגוריה לא נמצאה.");

    /// <summary>ממפה את תוצאת הפעולה לקוד HTTP.</summary>
    private IActionResult ToActionResult<T>(AttributeResult<T> result, string notFound) => result switch
    {
        AttributeResult<T>.Success s => Ok(s.Value),
        AttributeResult<T>.NotFound => NotFoundProblem(notFound),
        AttributeResult<T>.Conflict c => ConflictWithCurrent(c.Current!),
        AttributeResult<T>.Invalid i => Invalid(i.Field, i.Message),
        _ => throw new InvalidOperationException("Unhandled attribute result."),
    };

    /// <summary>404 בפורמט ProblemDetails.</summary>
    private ObjectResult NotFoundProblem(string title) => Problem(statusCode: StatusCodes.Status404NotFound, title: title);

    /// <summary>422 בפורמט ProblemDetails, עם השדה שצריך לתקן (errors).</summary>
    private static ObjectResult Invalid(string field, string message) =>
        new(new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = [message] })
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Title = message,
        })
        {
            StatusCode = StatusCodes.Status422UnprocessableEntity,
            ContentTypes = { "application/problem+json" },
        };

    /// <summary>409 בפורמט ProblemDetails, עם המצב העדכני בשדה current.</summary>
    private ObjectResult ConflictWithCurrent(object current)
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
