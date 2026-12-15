using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Store.BL.Caching;

/// <summary>מימוש מעל IMemoryCache, לשרת אחד, עם מספר גרסה במפתח (כמו MemoryCatalogCache).</summary>
public sealed class MemoryContentCache(IMemoryCache cache, IOptions<CacheOptions> options) : IContentCache
{
    private long _version;

    /// <summary>מפתח עם הגרסה הנוכחית; ערך שנטען נשמר לזמן שהוגדר (ברירת מחדל: שעה).</summary>
    public async Task<T?> GetAsync<T>(string key, Func<CancellationToken, Task<T?>> load, CancellationToken ct) where T : class
    {
        var versionedKey = $"content:v{Interlocked.Read(ref _version)}:{key}";
        if (cache.TryGetValue(versionedKey, out T? cached) && cached is not null)
        {
            return cached;
        }

        var value = await load(ct);
        if (value is not null)
        {
            cache.Set(versionedKey, value, options.Value.Content);
        }

        return value;
    }

    /// <summary>מעלה את הגרסה, כך שהקריאה הבאה טוענת מהמסד.</summary>
    public void Invalidate() => Interlocked.Increment(ref _version);
}
