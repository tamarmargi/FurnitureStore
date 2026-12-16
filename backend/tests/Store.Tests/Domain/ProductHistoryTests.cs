using Store.BL.Domain;
using Store.BL.Dtos.Products;

namespace Store.Tests.Domain;

/// <summary>רשומת מוצר ביומן השינויים (T-42, R7): השדות שהשתנו, והגרסה המלאה לשחזור.</summary>
public sealed class ProductHistoryTests
{
    /// <summary>בקשת שמירה מינימלית.</summary>
    private static SaveProductRequest Request(string name = "ספה", decimal price = 1000) => new(
        name, "SF-1", "sofa", null, null, null, null, [1], 1, "Purchase", "Published", [], null, null, null, null, null, null, 0m,
        null, null, null,
        [new ProductVariantData(5, "SF-1-A", price, null, 3, true, null, null, [], "AAAAAAAAB9A=")],
        [], [], [], [new ProductImageData("/a.webp", null, true, null)], [], "AAAAAAAAB9E=");

    /// <summary>שדה רגיל: הערך הקודם והחדש; רשימה: רק שם השדה; RowVersion לא נרשם.</summary>
    [Fact]
    public void Diff_ScalarsWithValues_ListsByName()
    {
        var changes = ProductHistory.Diff(Request(), Request("ספה חדשה", 1200) with { RowVersion = "AAAAAAAAB9I=" });

        Assert.Equal(2, changes.Count);
        Assert.Contains(new ProductChangeDto("name", "ספה", "ספה חדשה"), changes);
        Assert.Contains(new ProductChangeDto("variants", null, null), changes);
    }

    /// <summary>מוצר חדש: רק השדות שיש להם ערך.</summary>
    [Fact]
    public void Diff_Created_ListsOnlyFilledFields()
    {
        var changes = ProductHistory.Diff(null, Request());

        Assert.Contains(changes, c => c.Field == "name" && c.After == "ספה");
        Assert.DoesNotContain(changes, c => c.Field is "shortLine" or "labels" or "addons" or "rowVersion");
    }

    /// <summary>הגרסה נשמרת ונקראת בחזרה; רשומה בלי גרסה (Bulk) או תוכן לא מוכר מחזירים null.</summary>
    [Fact]
    public void Serialize_RoundTrip()
    {
        var snapshot = Request();
        var json = ProductHistory.Serialize([new ProductChangeDto("name", "א", "ב")], snapshot);

        Assert.Equal("ב", Assert.Single(ProductHistory.ReadChanges(json)).After);
        var read = ProductHistory.ReadSnapshot(json)!;
        Assert.Equal("ספה", read.Name);
        Assert.Equal(1000, Assert.Single(read.Variants!).Price);
        Assert.Null(ProductHistory.ReadSnapshot(ProductHistory.Serialize([], null)));
        Assert.Null(ProductHistory.ReadSnapshot("not json"));
        Assert.Empty(ProductHistory.ReadChanges(null));
    }
}
