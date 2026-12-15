using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Options;
using Store.BL.Caching;
using Store.BL.Dtos.Admin;

namespace Store.Tests.Caching;

/// <summary>בדיקות ה-Cache של לוח הבקרה: חישוב אחד, חישוב מחדש אחרי Invalidate, ופקיעה אחרי הזמן שהוגדר.</summary>
public sealed class MemoryDashboardCacheTests
{
    private readonly ManualClock _clock = new();
    private readonly MemoryDashboardCache _cache;
    private int _loads;

    /// <summary>Cache של דקה עם שעון ידני, כדי לבדוק פקיעה בלי לחכות באמת.</summary>
    public MemoryDashboardCacheTests() =>
        _cache = new MemoryDashboardCache(new MemoryCache(new MemoryCacheOptions { Clock = _clock }),
            Options.Create(new CacheOptions { Dashboard = TimeSpan.FromMinutes(1) }));

    /// <summary>שעון שמתקדם רק כשהבדיקה מקדמת אותו.</summary>
    private sealed class ManualClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    }

    /// <summary>"מחשב" מדדים וסופר כמה פעמים חושבו.</summary>
    private Task<DashboardStatsDto> LoadAsync(CancellationToken ct)
    {
        _loads++;
        return Task.FromResult(new DashboardStatsDto(_loads, 0, 0, 0, 0, 0, 0, DateTime.UtcNow));
    }

    /// <summary>שתי קריאות רצופות מחשבות פעם אחת; אחרי Invalidate (למשל שינוי סטטוס) מחשבים מחדש.</summary>
    [Fact]
    public async Task CachesUntilInvalidated()
    {
        await _cache.GetAsync(LoadAsync, CancellationToken.None);
        var cached = await _cache.GetAsync(LoadAsync, CancellationToken.None);
        _cache.Invalidate();
        var reloaded = await _cache.GetAsync(LoadAsync, CancellationToken.None);

        Assert.Equal(1, cached.PaidToday);
        Assert.Equal(2, reloaded.PaidToday);
    }

    /// <summary>לפני שעברה דקה משתמשים ב-Cache; אחריה מחשבים מחדש גם בלי Invalidate.</summary>
    [Fact]
    public async Task ExpiresAfterLifetime()
    {
        await _cache.GetAsync(LoadAsync, CancellationToken.None);
        _clock.UtcNow += TimeSpan.FromSeconds(59);
        var cached = await _cache.GetAsync(LoadAsync, CancellationToken.None);
        _clock.UtcNow += TimeSpan.FromSeconds(2);
        var reloaded = await _cache.GetAsync(LoadAsync, CancellationToken.None);

        Assert.Equal((1, 2), (cached.PaidToday, reloaded.PaidToday));
    }
}
