using Store.BL.Domain;

namespace Store.Tests.Domain;

/// <summary>חישובי עץ הקטגוריות (T-43): כתובת, רמה, גובה ותתי-עץ.</summary>
public sealed class CategoryTreeTests
{
    // living-room/sofas/corner, living-room/tables, bedroom
    private static readonly CategoryTree Tree = new(
    [
        (1, null, "living-room"),
        (2, 1, "sofas"),
        (3, 2, "corner"),
        (4, 1, "tables"),
        (5, null, "bedroom"),
    ]);

    /// <summary>הכתובת מורכבת מה-Slugs מהשורש, כמו בעץ של האתר.</summary>
    [Fact]
    public void Paths()
    {
        Assert.Equal("living-room/sofas/corner", Tree.PathOf(3));
        Assert.Equal("/category/living-room/tables", Tree.UrlOf(4));
        Assert.Equal(["/category/living-room/sofas", "/category/living-room/sofas/corner"], Tree.UrlsOfSubtree(2).Values);
    }

    /// <summary>רמה מהשורש וגובה מהקטגוריה ומטה.</summary>
    [Fact]
    public void LevelsAndHeights()
    {
        Assert.Equal((1, 2, 3), (Tree.LevelOf(1), Tree.LevelOf(2), Tree.LevelOf(3)));
        Assert.Equal((3, 2, 1, 1), (Tree.HeightOf(1), Tree.HeightOf(2), Tree.HeightOf(3), Tree.HeightOf(5)));
    }

    /// <summary>תת-עץ כולל את הקטגוריה עצמה; Slug תפוס נבדק רק אצל אותו אב, בלי הקטגוריה שמשנים.</summary>
    [Fact]
    public void SubtreeAndSlugs()
    {
        Assert.True(Tree.IsInSubtree(1, 3));
        Assert.True(Tree.IsInSubtree(2, 2));
        Assert.False(Tree.IsInSubtree(2, 4));
        Assert.True(Tree.SlugTaken(1, "tables"));
        Assert.False(Tree.SlugTaken(1, "tables", except: 4));
        Assert.False(Tree.SlugTaken(5, "tables"));
        Assert.True(Tree.SlugTaken(null, "bedroom"));
    }
}
