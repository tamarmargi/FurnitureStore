using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Store.BL.Dtos.Admin;

namespace Store.BL.Caching;

/// <summary>מימוש מעל IMemoryCache, לשרת אחד, עם מספר גרסה במפתח (כמו MemoryCatalogCache).</summary>
public sealed class MemoryDashboardCache(IMemoryCache cache, IOptions<CacheOptions> options) : IDashboardCache
{
    private long _version;

    /// <summary>מחזיר את המדדים לפי הגרסה הנוכחית, או מחשב ושומר לזמן שהוגדר (ברירת מחדל: 60 שניות).</summary>
    public async Task<DashboardStatsDto> GetAsync(Func<CancellationToken, Task<DashboardStatsDto>> load, CancellationToken ct)
    {
        var key = $"dashboard:v{Interlocked.Read(ref _version)}";
        if (cache.TryGetValue(key, out DashboardStatsDto? cached) && cached is not null)
        {
            return cached;
        }

        var stats = await load(ct);
        cache.Set(key, stats, options.Value.Dashboard);
        return stats;
    }

    /// <summary>מעלה את הגרסה, כך שהקריאה הבאה מחשבת מחדש מהמסד.</summary>
    public void Invalidate() => Interlocked.Increment(ref _version);
}
