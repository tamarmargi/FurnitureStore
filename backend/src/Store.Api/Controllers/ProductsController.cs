using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Catalog;
using Store.BL.Services.Catalog;

namespace Store.Api.Controllers;

/// <summary>רשימת המוצרים באתר: קטגוריה, מבצעים, וסינון.</summary>
[ApiController]
[Route("api/products")]
public sealed class ProductsController(ICatalogQueryService catalog) : ControllerBase
{
    /// <summary>
    /// עמוד אחד של כרטיסי מוצר לפי סינון, מיון ודפדוף בצד השרת (R1, F03, F05). 200 עם העמוד, הספירה הכוללת,
    /// ובעמוד הראשון גם המסננים עם מספר המוצרים לכל ערך וטווח המחיר (T-12).
    /// 400 עם ProblemDetails לפרמטר לא תקין, קטגוריה לא קיימת או מאפיין לא מוכר.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<ProductListDto>> Get([FromQuery] ProductQueryParameters parameters, CancellationToken ct) =>
        Ok(await catalog.GetProductsAsync(parameters, ct));
}
