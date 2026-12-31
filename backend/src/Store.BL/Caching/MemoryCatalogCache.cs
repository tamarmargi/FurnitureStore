using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Store.BL.Dtos.Catalog;

namespace Store.BL.Caching;

/// <summary>
/// מימוש מעל IMemoryCache, לשרת אחד. המפתח כולל מספר גרסה, ו-Invalidate מעלה את הגרסה:
/// כך כל הערכים הישנים מפסיקים לשמש מיד, וזו אותה שיטה שתעבוד גם ב-Redis עם כמה שרתים.
/// </summary>
public sealed class MemoryCatalogCache(IMemoryCache cache, IOptions<CacheOptions> options) : ICatalogCache
{
    private long _version;

    /// <summary>מחזיר את העץ מה-Cache לפי הגרסה הנוכחית, או טוען ושומר לזמן שהוגדר (ברירת מחדל: שעה).</summary>
    public async Task<IReadOnlyList<CategoryTreeDto>> GetCategoryTreeAsync(
        Func<CancellationToken, Task<IReadOnlyList<CategoryTreeDto>>> load, CancellationToken ct)
    {
        var key = $"catalog:v{Interlocked.Read(ref _version)}:category-tree";
        if (cache.TryGetValue(key, out IReadOnlyList<CategoryTreeDto>? cached) && cached is not null)
        {
            return cached;
        }

        var tree = await load(ct);
        cache.Set(key, tree, options.Value.Catalog);
        return tree;
    }

    /// <summary>מחזיר את "מבצעי השבוע" מה-Cache לפי הגרסה הנוכחית, או טוען ושומר לאותו זמן כמו העץ.</summary>
    public async Task<IReadOnlyList<ProductCardDto>> GetWeeklyDealsAsync(
        Func<CancellationToken, Task<IReadOnlyList<ProductCardDto>>> load, CancellationToken ct)
    {
        var key = $"catalog:v{Interlocked.Read(ref _version)}:weekly-deals";
        if (cache.TryGetValue(key, out IReadOnlyList<ProductCardDto>? cached) && cached is not null)
        {
            return cached;
        }

        var deals = await load(ct);
        cache.Set(key, deals, options.Value.Catalog);
        return deals;
    }

    /// <summary>מחזיר את מפת האתר מה-Cache לפי הגרסה הנוכחית, או טוען ושומר לאותו זמן כמו העץ.</summary>
    public async Task<IReadOnlyList<SitemapEntryDto>> GetSitemapAsync(
        Func<CancellationToken, Task<IReadOnlyList<SitemapEntryDto>>> load, CancellationToken ct)
    {
        var key = $"catalog:v{Interlocked.Read(ref _version)}:sitemap";
        if (cache.TryGetValue(key, out IReadOnlyList<SitemapEntryDto>? cached) && cached is not null)
        {
            return cached;
        }

        var entries = await load(ct);
        cache.Set(key, entries, options.Value.Catalog);
        return entries;
    }

    /// <summary>מחזיר את מילון החיפוש מה-Cache לפי הגרסה הנוכחית, או טוען ושומר לאותו זמן כמו העץ.</summary>
    public async Task<IReadOnlyCollection<string>> GetSearchVocabularyAsync(
        Func<CancellationToken, Task<IReadOnlyCollection<string>>> load, CancellationToken ct)
    {
        var key = $"catalog:v{Interlocked.Read(ref _version)}:search-vocabulary";
        if (cache.TryGetValue(key, out IReadOnlyCollection<string>? cached) && cached is not null)
        {
            return cached;
        }

        var words = await load(ct);
        cache.Set(key, words, options.Value.Catalog);
        return words;
    }

    /// <summary>מעלה את הגרסה, כך שהקריאה הבאה טוענת מחדש מהמסד. הערכים הישנים פגים לבד.</summary>
    public void Invalidate() => Interlocked.Increment(ref _version);
}
