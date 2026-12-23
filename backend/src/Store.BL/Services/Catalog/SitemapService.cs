using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Catalog;

/// <summary>מפת האתר למנועי חיפוש (T-50, F36).</summary>
public interface ISitemapService
{
    /// <summary>
    /// כל העמודים הציבוריים: דף הבית, אולם התצוגה, המבצעים, הקטגוריות המוצגות, המוצרים המוצגים ועמודי התוכן שאינם
    /// ריקים. מגיע מה-Cache של הקטלוג.
    /// </summary>
    Task<IReadOnlyList<SitemapEntryDto>> GetEntriesAsync(CancellationToken ct);
}

/// <summary>בונה את הרשימה מעץ הקטגוריות שב-Cache, משאילתה אחת למוצרים ומרשימת עמודי התוכן.</summary>
public sealed class SitemapService(
    ICatalogQueryService catalog,
    IProductRepository products,
    IContentRepository content,
    ICatalogCache cache) : ISitemapService
{
    /// <summary>The fixed pages, in the order they appear in the file.</summary>
    private static readonly string[] FixedPaths = ["/", "/store", "/contact", "/sale"];

    /// <summary>מחזיר את הרשימה מה-Cache, וטוען אותה מהמסד רק כשאין בו.</summary>
    public Task<IReadOnlyList<SitemapEntryDto>> GetEntriesAsync(CancellationToken ct) =>
        cache.GetSitemapAsync(LoadAsync, ct);

    /// <summary>
    /// טוען את כל הכתובות. מוצר נכלל רק אם הוא מפורסם ומשויך לקטגוריה מוצגת, כמו בעמוד המוצר עצמו, כך שאין במפה
    /// כתובת שעונה 404.
    /// </summary>
    private async Task<IReadOnlyList<SitemapEntryDto>> LoadAsync(CancellationToken ct)
    {
        var nodes = Flatten(await catalog.GetCategoryTreeAsync(ct)).ToList();
        var productRows = await products.ListPublicForSitemapAsync(nodes.Select(n => n.Id).ToList(), ct);
        var pages = await content.ListPagesAsync(ct);

        return FixedPaths.Select(path => new SitemapEntryDto(path, null))
            .Concat(nodes.Select(n => new SitemapEntryDto(CategoryTree.PathPrefix + EscapePath(n.Path), null)))
            .Concat(productRows.Select(p => new SitemapEntryDto(ProductPaths.Of(Uri.EscapeDataString(p.Slug)), p.UpdatedAt)))
            .Concat(pages
                .Where(p => ContentRules.IsPublishedPage(p.Slug, p.IsEmpty))
                .Select(p => new SitemapEntryDto($"/page/{Uri.EscapeDataString(p.Slug)}", p.UpdatedAt)))
            .ToList()
            .AsReadOnly();
    }

    /// <summary>מקודד כל Slug בנתיב הקטגוריה בנפרד, ומשאיר את ה-"/" ביניהם.</summary>
    private static string EscapePath(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>כל הצמתים בעץ, כולל הצאצאים, ברשימה שטוחה.</summary>
    private static IEnumerable<CategoryTreeDto> Flatten(IEnumerable<CategoryTreeDto> nodes) =>
        nodes.SelectMany(n => Flatten(n.Children).Prepend(n));
}
