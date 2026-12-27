using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Internal;
using Microsoft.Extensions.Options;
using Store.BL.Caching;

namespace Store.Tests.Caching;

/// <summary>
/// בדיקות ה-Cache של התוכן (פרטי החנות, הפס העליון, הבאנרים ועמודי התוכן): טעינה אחת לכל מפתח, טעינה מחדש של כל
/// המפתחות אחרי Invalidate, פקיעה אחרי הזמן שהוגדר, וערך ריק שלא נשמר.
/// </summary>
public sealed class MemoryContentCacheTests
{
    private readonly ManualClock _clock = new();
    private readonly MemoryContentCache _cache;
    private readonly Dictionary<string, int> _loads = [];

    /// <summary>Cache של שעה עם שעון ידני, כדי לבדוק פקיעה בלי לחכות באמת.</summary>
    public MemoryContentCacheTests() =>
        _cache = new MemoryContentCache(new MemoryCache(new MemoryCacheOptions { Clock = _clock }),
            Options.Create(new CacheOptions { Content = TimeSpan.FromHours(1) }));

    /// <summary>שעון שמתקדם רק כשהבדיקה מקדמת אותו.</summary>
    private sealed class ManualClock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);
    }

    /// <summary>"טוען" ערך למפתח, וסופר כמה פעמים כל מפתח נטען.</summary>
    private Task<string> GetAsync(string key) =>
        _cache.GetAsync<string>(key, _ =>
        {
            _loads[key] = _loads.GetValueOrDefault(key) + 1;
            return Task.FromResult<string?>($"{key}#{_loads[key]}");
        }, CancellationToken.None)!;

    /// <summary>כל מפתח נטען פעם אחת; שמירה בממשק התוכן (Invalidate) מרעננת את כל המפתחות, לא רק את מה שנשמר.</summary>
    [Fact]
    public async Task CachesEachKey_UntilInvalidated()
    {
        await GetAsync("site");
        await GetAsync("banners");
        Assert.Equal("site#1", await GetAsync("site"));
        Assert.Equal("banners#1", await GetAsync("banners"));

        _cache.Invalidate();

        Assert.Equal("site#2", await GetAsync("site"));
        Assert.Equal("banners#2", await GetAsync("banners"));
    }

    /// <summary>לפני שעברה שעה משתמשים ב-Cache; אחריה טוענים מחדש גם בלי Invalidate.</summary>
    [Fact]
    public async Task ExpiresAfterLifetime()
    {
        await GetAsync("site");
        _clock.UtcNow += TimeSpan.FromMinutes(59);
        Assert.Equal("site#1", await GetAsync("site"));

        _clock.UtcNow += TimeSpan.FromMinutes(2);
        Assert.Equal("site#2", await GetAsync("site"));
    }

    /// <summary>טעינה שהחזירה null (למשל שגיאה שנבלעה) לא נשמרת, והקריאה הבאה מנסה שוב.</summary>
    [Fact]
    public async Task DoesNotCacheNull()
    {
        var loads = 0;
        Task<string?> Missing(CancellationToken _)
        {
            loads++;
            return Task.FromResult<string?>(null);
        }

        await _cache.GetAsync("page:about", Missing, CancellationToken.None);
        await _cache.GetAsync("page:about", Missing, CancellationToken.None);

        Assert.Equal(2, loads);
    }
}
