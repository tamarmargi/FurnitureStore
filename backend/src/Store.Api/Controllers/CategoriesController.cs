using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Catalog;
using Store.BL.Services.Catalog;

namespace Store.Api.Controllers;

/// <summary>הקטגוריות לתפריט ולדף הבית.</summary>
[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(ICatalogQueryService catalog) : ControllerBase
{
    /// <summary>עץ הקטגוריות המוצגות, עם "החל מ-X ₪" לכל קטגוריה (F01). מגיע מ-Cache של שעה.</summary>
    [HttpGet("tree")]
    public async Task<ActionResult<IReadOnlyList<CategoryTreeDto>>> GetTree(CancellationToken ct) =>
        Ok(await catalog.GetCategoryTreeAsync(ct));

    /// <summary>
    /// הנתיב הנוכחי של קטגוריה שהכתובת שלה השתנתה או שנמחקה (D36), כדי שהאתר יענה עליה 301 (T-50).
    /// 200 עם הנתיב החדש, או 404 כשאין הפניה לקטגוריה מוצגת.
    /// </summary>
    [HttpGet("redirect")]
    public async Task<ActionResult<CategoryRedirectDto>> GetRedirect([FromQuery] string? path, CancellationToken ct)
    {
        var target = string.IsNullOrWhiteSpace(path) ? null : await catalog.FindCategoryRedirectAsync(path, ct);
        return target is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "אין הפניה לכתובת הזו.")
            : Ok(new CategoryRedirectDto(target));
    }
}
