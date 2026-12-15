using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Content;
using Store.BL.Services.Content;

namespace Store.Api.Controllers;

/// <summary>תוכן האתר (F28, F24, F25): פרטי החנות והפס העליון, הבאנרים בדף הבית ועמודי התוכן. הכול מ-Cache של שעה.</summary>
[ApiController]
[Route("api")]
public sealed class ContentController(IContentQueryService contentQuery) : ControllerBase
{
    /// <summary>שם החנות, כתובת, טלפון, שעות פתיחה, תמונות אולם התצוגה וההודעות בפס העליון. לכל עמוד.</summary>
    [HttpGet("site")]
    public async Task<ActionResult<SiteInfoDto>> GetSite(CancellationToken ct) =>
        Ok(await contentQuery.GetSiteInfoAsync(ct));

    /// <summary>הבאנרים שמוצגים עכשיו בדף הבית, לפי הסדר.</summary>
    [HttpGet("banners")]
    public async Task<ActionResult<IReadOnlyList<BannerDto>>> GetBanners(CancellationToken ct) =>
        Ok(await contentQuery.GetBannersAsync(ct));

    /// <summary>עמוד תוכן (אודות, תקנון, פרטיות, משלוחים והחזרות, נגישות). 200, או 404 כשאין כזה או שהוא עוד ריק.</summary>
    [HttpGet("pages/{slug}")]
    public async Task<ActionResult<ContentPageDto>> GetPage(string slug, CancellationToken ct)
    {
        var page = slug.Length > 200 ? null : await contentQuery.GetPageAsync(slug, ct);
        return page is null
            ? Problem(statusCode: StatusCodes.Status404NotFound, title: "העמוד לא נמצא.")
            : Ok(page);
    }
}
