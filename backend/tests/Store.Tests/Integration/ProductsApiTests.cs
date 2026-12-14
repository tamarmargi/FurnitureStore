using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Common;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות רשימת המוצרים מול נתוני בדיקה אמיתיים: כל תוצאה נבדקת מול חישוב ישיר במסד, כדי לוודא שהסינון, המיון,
/// הספירה והדפדוף נכונים (R1).
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ProductsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 400, LeadCount = 10 };

    // הנתונים נוצרים פעם אחת לכל הבדיקות במחלקה (הן רצות ברצף, ואף אחת לא משאירה שינוי), כדי לחסוך זמן.
    private static bool _seeded;

    /// <summary>נתוני בדיקה ו-Cache נקי, פעם אחת לפני הבדיקה הראשונה במחלקה.</summary>
    public async Task InitializeAsync()
    {
        if (_seeded)
        {
            return;
        }

        await using (var db = fixture.CreateDbContext())
        {
            await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
        }

        InvalidateCache();
        _seeded = true;
    }

    /// <summary>אין מה לנקות: כל בדיקה מחזירה את הנתונים כמו שהיו.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>מבטל את ה-Cache של הקטלוג בשרת הבדיקה.</summary>
    private void InvalidateCache() => fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();

    /// <summary>קורא לרשימה עם ה-Query String שקיבל.</summary>
    private async Task<PagedResult<ProductCardDto>> GetAsync(string query) =>
        (await fixture.Factory.CreateClient().GetFromJsonAsync<PagedResult<ProductCardDto>>($"/api/products?{query}"))!;

    /// <summary>
    /// ברירת המחדל: רק מוצרים מוצגים, 16 בעמוד, הספירה תואמת את המסד, ומיון "מומלץ" (במלאי, אחר כך הכי נמכרים).
    /// </summary>
    [Fact]
    public async Task Default_ReturnsPublishedInRecommendedOrder()
    {
        var result = await GetAsync("");

        await using var db = fixture.CreateDbContext();
        Assert.Equal(await db.Products.CountAsync(p => p.Status == ProductStatus.Published), result.Total);
        Assert.Equal(16, result.Items.Count);

        var keys = await db.Products
            .Where(p => result.Items.Select(i => i.Id).Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.IsInStock, p.SalesCount));
        var ordered = result.Items.Select(i => keys[i.Id]).ToList();
        Assert.Equal(ordered.OrderByDescending(k => k.IsInStock).ThenByDescending(k => k.SalesCount), ordered);
    }

    /// <summary>קטגוריה ראשית כוללת את כל תתי-הקטגוריות שלה.</summary>
    [Fact]
    public async Task Category_IncludesSubcategories()
    {
        var result = await GetAsync("category=bedroom&pageSize=48");

        await using var db = fixture.CreateDbContext();
        var expected = await db.Products.CountAsync(p => p.Status == ProductStatus.Published
            && p.Categories.Any(pc => pc.Category.Slug == "bedroom" || pc.Category.Parent!.Slug == "bedroom"));
        Assert.Equal(expected, result.Total);

        var subcategory = await GetAsync("category=bedroom/separate-beds&pageSize=48");
        Assert.True(subcategory.Total > 0 && subcategory.Total < result.Total);
    }

    /// <summary>טווח מחיר לפי המחיר בפועל, ממוין עולה, ובלי מוצרי "מחיר לפי הצעה".</summary>
    [Fact]
    public async Task PriceRange_SortedByPriceAscending()
    {
        var result = await GetAsync("priceMin=1000&priceMax=4000&sort=price&pageSize=48");

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, i => Assert.InRange(i.Price!.Value, 1000, 4000));
        Assert.Equal(result.Items.Select(i => i.Price).Order(), result.Items.Select(i => i.Price));
        Assert.DoesNotContain(result.Items, i => i.IsPriceOnRequest);

        var descending = await GetAsync("priceMin=1000&priceMax=4000&sort=price&dir=desc&pageSize=48");
        Assert.Equal(descending.Items.Select(i => i.Price).OrderDescending(), descending.Items.Select(i => i.Price));
    }

    /// <summary>
    /// מסנן צבע: כל מוצר שחזר יש לו וריאציה שאפשר לקנות בצבע הזה. שני צבעים = או (יותר תוצאות), צבע ומידה = וגם (פחות).
    /// </summary>
    [Fact]
    public async Task AttributeFilters_OrWithinAndAcross()
    {
        await using var db = fixture.CreateDbContext();
        var colors = await db.AttributeOptions.Where(o => o.Attribute.Code == "color").OrderBy(o => o.Id).Select(o => o.Id).Take(2).ToListAsync();
        var size = await db.AttributeOptions.Where(o => o.Attribute.Code == "mattress_size").OrderBy(o => o.Id).Select(o => o.Id).FirstAsync();

        var one = await GetAsync($"attr=color:{colors[0]}&pageSize=48");
        var either = await GetAsync($"attr=color:{colors[0]},color:{colors[1]}&pageSize=48");
        var both = await GetAsync($"attr=color:{colors[0]}&attr=mattress_size:{size}&pageSize=48");

        var matching = await db.Products
            .Where(p => one.Items.Select(i => i.Id).Contains(p.Id))
            .CountAsync(p => p.Variants.Any(v => v.IsAvailable && (v.Stock == null || v.Stock > 0)
                                                 && v.AttributeValues.Any(a => a.OptionId == colors[0])));
        Assert.Equal(one.Items.Count, matching);
        Assert.True(either.Total >= one.Total);
        Assert.True(both.Total <= one.Total);
    }

    /// <summary>"במלאי" ו"במבצע" מחזירים רק מוצרים שעומדים בתנאי.</summary>
    [Fact]
    public async Task InStockAndOnSale_Filters()
    {
        var result = await GetAsync("inStock=true&onSale=true&pageSize=48");

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, i =>
        {
            Assert.True(i.IsInStock);
            Assert.True(i.IsOnSale);
            Assert.Contains("Sale", i.Labels);
        });
    }

    /// <summary>הדפדוף יציב: עמוד 2 ממשיך את עמוד 1 בלי כפילויות, וכל העמודים יחד הם בדיוק כל התוצאות.</summary>
    [Fact]
    public async Task Paging_IsStableAndComplete()
    {
        var first = await GetAsync("category=living-room&sort=newest&pageSize=10");
        var ids = new List<int>();
        for (var page = 1; page <= (first.Total + 9) / 10; page++)
        {
            ids.AddRange((await GetAsync($"category=living-room&sort=newest&pageSize=10&page={page}")).Items.Select(i => i.Id));
        }

        Assert.Equal(first.Total, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    /// <summary>מוצר שנמצא רק בקטגוריה מוסתרת לא מופיע ברשימה. בסוף הקטגוריה חוזרת להיות מוצגת.</summary>
    [Fact]
    public async Task ProductsInHiddenCategory_AreExcluded()
    {
        await using var db = fixture.CreateDbContext();
        var armchairs = await db.Categories.SingleAsync(c => c.Slug == "armchairs");
        var armchairIds = await db.ProductCategories.Where(pc => pc.CategoryId == armchairs.Id).Select(pc => pc.ProductId).ToListAsync();
        await db.Categories.Where(c => c.Id == armchairs.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, false));
        InvalidateCache();

        try
        {
            var result = await GetAsync("category=living-room&pageSize=48");
            var all = new List<int>();
            for (var page = 1; page <= (result.Total + 47) / 48; page++)
            {
                all.AddRange((await GetAsync($"category=living-room&pageSize=48&page={page}")).Items.Select(i => i.Id));
            }

            Assert.NotEmpty(armchairIds);
            Assert.DoesNotContain(all, armchairIds.Contains);
        }
        finally
        {
            await db.Categories.Where(c => c.Id == armchairs.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, true));
            InvalidateCache();
        }
    }

    /// <summary>מסנן מאפיין ריק (?attr= או בסוף רשימה) מדולג ולא מפיל את השרת.</summary>
    [Theory]
    [InlineData("attr=")]
    [InlineData("attr=&attr=")]
    [InlineData("attr=,,")]
    public async Task EmptyAttr_IsIgnored(string query)
    {
        var response = await fixture.Factory.CreateClient().GetAsync($"/api/products?{query}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>דוגמאות הצבע בכרטיס מגיעות באותו סדר בכל קריאה, לפי סדר הערכים במאפיין.</summary>
    [Fact]
    public async Task Swatches_HaveStableOrder()
    {
        var first = await GetAsync("pageSize=48");
        var second = await GetAsync("pageSize=48");

        await using var db = fixture.CreateDbContext();
        var sortOrder = await db.AttributeOptions.ToDictionaryAsync(o => o.Id, o => o.SortOrder);
        Assert.All(first.Items, item =>
        {
            var ids = item.Swatches.Select(s => s.OptionId).ToList();
            Assert.Equal(ids.OrderBy(id => sortOrder[id]).ThenBy(id => id), ids);
        });
        Assert.Equal(
            first.Items.Select(i => string.Join(",", i.Swatches.Select(s => s.OptionId))),
            second.Items.Select(i => string.Join(",", i.Swatches.Select(s => s.OptionId))));
    }

    /// <summary>קטגוריה לא קיימת, מאפיין לא מוכר, ערך שלא שייך למאפיין, או מותג לא קיים: 400 עם השדה הבעייתי.</summary>
    [Theory]
    [InlineData("category=no-such-category", "Category")]
    [InlineData("attr=no_such_attr:1", "Attr")]
    [InlineData("attr=color:999999", "Attr")]
    [InlineData("attr=sofa_bed:3-6", "Attr")]
    [InlineData("attr=sofa_bed:false", "Attr")]
    [InlineData("brand=999999", "Brand")]
    [InlineData("priceMax=100000000000", "PriceMax")]
    [InlineData("priceMin=10.555", "PriceMin")]
    public async Task UnknownValues_Return400(string query, string field)
    {
        var response = await fixture.Factory.CreateClient().GetAsync($"/api/products?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
    }
}
