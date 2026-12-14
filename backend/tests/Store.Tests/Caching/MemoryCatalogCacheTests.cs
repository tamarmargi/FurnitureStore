using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;

namespace Store.Tests.Caching;

/// <summary>בדיקות ה-Cache של הקטלוג: טעינה אחת, וטעינה מחדש אחרי Invalidate.</summary>
public sealed class MemoryCatalogCacheTests
{
    private readonly MemoryCatalogCache _cache = new(
        new MemoryCache(new MemoryCacheOptions()), Options.Create(new CacheOptions()));

    private int _loads;

    /// <summary>טוען "מהמסד" וסופר כמה פעמים נטען.</summary>
    private Task<IReadOnlyList<CategoryTreeDto>> LoadAsync(CancellationToken ct)
    {
        _loads++;
        IReadOnlyList<CategoryTreeDto> tree = [new(_loads, $"קטגוריה {_loads}", "slug", "slug", null, true, 100, [])];
        return Task.FromResult(tree);
    }

    /// <summary>שתי קריאות רצופות טוענות מהמסד פעם אחת בלבד, ומחזירות את אותו עץ.</summary>
    [Fact]
    public async Task SecondCall_UsesCache()
    {
        var first = await _cache.GetCategoryTreeAsync(LoadAsync, CancellationToken.None);
        var second = await _cache.GetCategoryTreeAsync(LoadAsync, CancellationToken.None);

        Assert.Equal(1, _loads);
        Assert.Same(first, second);
    }

    /// <summary>אחרי Invalidate (למשל שמירת קטגוריה) הקריאה הבאה טוענת מחדש.</summary>
    [Fact]
    public async Task Invalidate_ForcesReload()
    {
        await _cache.GetCategoryTreeAsync(LoadAsync, CancellationToken.None);

        _cache.Invalidate();
        var reloaded = await _cache.GetCategoryTreeAsync(LoadAsync, CancellationToken.None);

        Assert.Equal(2, _loads);
        Assert.Equal(2, reloaded[0].Id);
    }
}
