using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Startup;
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

    /// <summary>
    /// השלמה אוטומטית לשורת החיפוש (F02, R2): עד 6 מוצרים עם תמונה ומחיר, וקטגוריות מתאימות.
    /// 400 לפחות מ-2 תווים. מוגבל במספר הבקשות לדקה, כי נקרא בכל הקלדה (R11).
    /// </summary>
    [HttpGet("suggest")]
    [EnableRateLimiting(RateLimitingStartup.SearchPolicy)]
    public async Task<ActionResult<SuggestionsDto>> Suggest([FromQuery] SuggestQuery query, CancellationToken ct) =>
        Ok(await catalog.SuggestAsync(query, ct));
}
