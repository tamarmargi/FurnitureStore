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
}
