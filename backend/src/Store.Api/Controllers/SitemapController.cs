using System.Globalization;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Store.BL;
using Store.BL.Services.Catalog;

namespace Store.Api.Controllers;

/// <summary>מפת האתר למנועי חיפוש (T-50, F36). שרת האתר מגיש אותה בכתובת /sitemap.xml.</summary>
[ApiController]
public sealed class SitemapController(ISitemapService sitemap, IOptions<StoreOptions> store) : ControllerBase
{
    private static readonly XNamespace Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

    /// <summary>קובץ sitemap בפורמט XML, עם כתובות מלאות לפי Store:PublicBaseUrl.</summary>
    [HttpGet("/api/sitemap.xml")]
    public async Task<ContentResult> Get(CancellationToken ct)
    {
        var entries = await sitemap.GetEntriesAsync(ct);
        var baseUrl = store.Value.PublicBaseUrl.TrimEnd('/');
        var urlset = new XElement(Ns + "urlset",
            entries.Select(e => new XElement(Ns + "url",
                new XElement(Ns + "loc", baseUrl + e.Path),
                e.LastModifiedUtc is { } modified
                    ? new XElement(Ns + "lastmod", modified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                    : null)));

        return Content(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + urlset.ToString(SaveOptions.DisableFormatting),
            "application/xml; charset=utf-8");
    }
}
