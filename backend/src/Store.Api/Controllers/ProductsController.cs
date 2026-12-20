using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Startup;
using Store.BL.Dtos.Catalog;
using Store.BL.Results;
using Store.BL.Services.Catalog;

namespace Store.Api.Controllers;

/// <summary>המוצרים באתר: רשימה עם סינון, השלמה אוטומטית לחיפוש, ועמוד מוצר.</summary>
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

    /// <summary>
    /// "מבצעי השבוע" בדף הבית (D54): עד 8 כרטיסי מוצר, קודם אלה שהמנהלת סימנה ואחריהם מוצרים במבצע. 200 גם כשאין
    /// (רשימה ריקה). בנתיב משלו, ולא תחת api/products, כדי שלא יתנגש עם Slug של מוצר.
    /// </summary>
    [HttpGet("/api/home/deals")]
    public async Task<ActionResult<IReadOnlyList<ProductCardDto>>> GetWeeklyDeals(CancellationToken ct) =>
        Ok(await catalog.GetWeeklyDealsAsync(ct));

    /// <summary>
    /// עמוד מוצר לפי Slug (R3, F06–F09). 200 עם המוצר ומטריצת הווריאציות המלאה. 301 ל-Slug הנוכחי כשהכתובת השתנתה,
    /// או לעמוד הקטגוריה כשהמוצר נמחק (D38).
    /// 404 עם ProblemDetails "המוצר אינו זמין" ו-similarProducts כשהמוצר לא קיים או לא מוצג, ועם movedTo (כתובת
    /// הקטגוריה באתר) כשהמוצר נמחק (D38, D51).
    /// </summary>
    [HttpGet("{slug}")]
    [ProducesResponseType(StatusCodes.Status301MovedPermanently)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProductDetailsDto>> GetBySlug(string slug, CancellationToken ct)
    {
        return await catalog.GetProductPageAsync(slug, ct) switch
        {
            ProductPageResult.Found f => Ok(f.Product),
            ProductPageResult.Moved m => RedirectPermanent($"/api/products/{Uri.EscapeDataString(m.Slug)}"),
            // כתובת של האתר (לא של ה-API), למשל הקטגוריה של מוצר שנמחק: 404 עם movedTo, ולא 301, כי fetch היה עוקב
            // אחרי הפניה לנתיב שאינו API בעצמו (D51). האתר עונה ללקוח 301 לכתובת הזו.
            ProductPageResult.MovedTo t => ProductNotFound([], t.Path),
            ProductPageResult.NotFound n => ProductNotFound(n.SimilarProducts),
            _ => throw new InvalidOperationException("Unhandled product page result."),
        };
    }

    /// <summary>404 בפורמט ProblemDetails, עם המוצרים הדומים, ו-movedTo (כתובת באתר) כשהמוצר נמחק ויש לאן להפנות.</summary>
    private ObjectResult ProductNotFound(IReadOnlyList<ProductCardDto> similarProducts, string? movedTo = null)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, StatusCodes.Status404NotFound, "המוצר אינו זמין.");
        problem.Extensions["similarProducts"] = similarProducts;
        if (movedTo is not null)
        {
            problem.Extensions["movedTo"] = movedTo;
        }
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status404NotFound,
            ContentTypes = { "application/problem+json" },
        };
    }
}
