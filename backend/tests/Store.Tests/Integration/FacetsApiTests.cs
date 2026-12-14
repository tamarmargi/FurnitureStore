using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות המסננים (Facets) וטווח המחיר (T-12). הבדיקה המרכזית: המספר שמוצג ליד כל ערך שווה בדיוק למספר המוצרים
/// שיחזרו אם הלקוח יבחר בו. כך הלקוח לא לוחץ על "אפור (20)" ומקבל 18.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class FacetsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 100, LeadCount = 10 };
    private static bool _seeded;

    /// <summary>נתוני בדיקה ו-Cache נקי, פעם אחת לכל הבדיקות במחלקה.</summary>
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

        fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();
        _seeded = true;
    }

    /// <summary>הבדיקות לא משנות נתונים.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>קורא לרשימה עם ה-Query String שקיבל.</summary>
    private async Task<ProductListDto> GetAsync(string query) =>
        (await fixture.Factory.CreateClient().GetFromJsonAsync<ProductListDto>($"/api/products?{query}"))!;

    /// <summary>הפרמטר שבוחר ערך במסנן, כמו שהאתר ישלח אותו.</summary>
    private static string Select(FacetDto facet, FacetValueDto value) =>
        facet.Type == "brand" ? $"brand={value.Value}" : $"attr={facet.Code}:{value.Value}";

    /// <summary>
    /// בלי בחירה: כל ערך בכל מסנן (צבע, מידה, חומר, ארגז מצעים, מותג) שווה לתוצאה אחרי שבוחרים בו.
    /// המסננים מגיעים לפי ההגדרות של הקטגוריה, כולל מה שעובר בירושה מקטגוריית האב.
    /// </summary>
    [Fact]
    public async Task EveryFacetCount_EqualsFilteredTotal()
    {
        var result = await GetAsync("category=bedroom/separate-beds");

        Assert.NotNull(result.Facets);
        Assert.Contains(result.Facets, f => f.Code == "color");
        Assert.Contains(result.Facets, f => f.Code == "mattress_size");
        foreach (var facet in result.Facets.Where(f => f.Type != "range"))
        {
            foreach (var value in facet.Values)
            {
                var filtered = await GetAsync($"category=bedroom/separate-beds&{Select(facet, value)}");
                Assert.True(value.Count == filtered.Total, $"{facet.Code}={value.Label}: facet {value.Count}, results {filtered.Total}");
            }
        }
    }

    /// <summary>
    /// אחרי שבחרו צבע: צבע אחר מראה כמה מוצרים יהיו עם "או" (שני הצבעים), והמידות נספרות רק בתוך הצבע שנבחר ("וגם").
    /// </summary>
    [Fact]
    public async Task SelectedAttribute_CountsAsOr_OthersAsAnd()
    {
        var initial = await GetAsync("category=bedroom");
        var colors = initial.Facets!.Single(f => f.Code == "color").Values;
        var first = colors[0];
        var query = $"category=bedroom&attr=color:{first.Value}";

        var result = await GetAsync(query);
        var colorFacet = result.Facets!.Single(f => f.Code == "color");
        Assert.True(colorFacet.Values.Single(v => v.Value == first.Value).Selected);

        foreach (var other in colorFacet.Values.Where(v => v.Value != first.Value))
        {
            var onlyOther = await GetAsync($"category=bedroom&attr=color:{other.Value}");
            Assert.Equal(onlyOther.Total, other.Count);
        }

        foreach (var size in result.Facets!.Single(f => f.Code == "mattress_size").Values)
        {
            var both = await GetAsync($"{query}&attr=mattress_size:{size.Value}");
            Assert.Equal(both.Total, size.Count);
        }
    }

    /// <summary>
    /// טווח המחיר מחושב בלי מסנן המחיר, ותואם את המוצר הזול והיקר בתוצאות. מוצר במבצע נספר לפי המחיר שמשלמים.
    /// </summary>
    [Fact]
    public async Task PriceRange_IgnoresPriceFilter_AndMatchesCheapestAndMostExpensive()
    {
        var withoutPrice = await GetAsync("category=living-room");
        var withPrice = await GetAsync("category=living-room&priceMin=3000&priceMax=5000");
        var cheapest = await GetAsync("category=living-room&sort=price&dir=asc&pageSize=1");
        var priciest = await GetAsync("category=living-room&sort=price&dir=desc&pageSize=1");

        Assert.Equal(withoutPrice.PriceRange, withPrice.PriceRange);
        Assert.Equal(cheapest.Items[0].Price, withoutPrice.PriceRange!.Min);
        Assert.Equal(priciest.Items[0].Price, withoutPrice.PriceRange.Max);
    }

    /// <summary>
    /// מסנן טווח מספרי (רמת קושי במזרנים): Min/Max הם הערכים הקיצוניים במוצרים, ובחירת כל הטווח מחזירה את כולם.
    /// </summary>
    [Fact]
    public async Task NumberFacet_ReturnsMinMax()
    {
        var result = await GetAsync("category=mattresses");
        var firmness = result.Facets!.Single(f => f.Code == "firmness");

        Assert.Equal("range", firmness.Type);
        Assert.True(firmness.Min >= 1 && firmness.Max <= 10 && firmness.Min <= firmness.Max);
        var all = await GetAsync($"category=mattresses&attr=firmness:{firmness.Min:0}-{firmness.Max:0}");
        Assert.Equal(result.Total, all.Total);
    }

    /// <summary>מותג שנבחר נשאר במסנן עם 0 כשאין לו תוצאות, כדי שאפשר יהיה לבטל אותו.</summary>
    [Fact]
    public async Task SelectedBrandWithNoResults_StaysVisible()
    {
        await using var db = fixture.CreateDbContext();
        var brand = await db.Brands.OrderBy(b => b.Id).FirstAsync();

        var result = await GetAsync($"category=bedroom&priceMax=1&brand={brand.Id}");

        var value = result.Facets!.Single(f => f.Code == "brand").Values.Single(v => v.Value == brand.Id.ToString());
        Assert.True(value.Selected);
        Assert.Equal(0, value.Count);
        Assert.Equal(brand.Name, value.Label);
    }

    /// <summary>
    /// מאפיין שמשויך גם לקטגוריית האב (כמסנן) וגם לבת (לא כמסנן): השיוך של הקטגוריה הקרובה קובע, ולכן אין לו מסנן בבת.
    /// בקטגוריית האב עצמה הוא נשאר מסנן.
    /// </summary>
    [Fact]
    public async Task ChildBinding_OverridesParentBinding()
    {
        await using var db = fixture.CreateDbContext();
        var child = await db.Categories.SingleAsync(c => c.Slug == "separate-beds");
        var material = await db.Attributes.SingleAsync(a => a.Code == "material");
        db.CategoryAttributes.Add(new Store.DAL.Entities.CategoryAttribute
        {
            CategoryId = child.Id,
            AttributeId = material.Id,
            IsFilter = false,
        });
        await db.SaveChangesAsync();

        try
        {
            var childResult = await GetAsync("category=bedroom/separate-beds");
            var parentResult = await GetAsync("category=bedroom");

            Assert.DoesNotContain(childResult.Facets!, f => f.Code == "material");
            Assert.Contains(parentResult.Facets!, f => f.Code == "material");
            Assert.Equal("color", childResult.Facets![0].Code);
        }
        finally
        {
            await db.CategoryAttributes.Where(ca => ca.CategoryId == child.Id && ca.AttributeId == material.Id).ExecuteDeleteAsync();
        }
    }

    /// <summary>ערך שנבחר נשאר במסנן גם כשאין לו מוצרים, כדי שאפשר יהיה לבטל אותו.</summary>
    [Fact]
    public async Task SelectedValueWithNoResults_StaysVisible()
    {
        await using var db = fixture.CreateDbContext();
        var unusedSize = await db.AttributeOptions
            .Where(o => o.Attribute.Code == "mattress_size")
            .OrderByDescending(o => o.Id)
            .Select(o => o.Id)
            .FirstAsync();

        var result = await GetAsync($"category=bedroom&priceMax=1&attr=mattress_size:{unusedSize}");

        var size = result.Facets!.Single(f => f.Code == "mattress_size").Values.Single(v => v.Value == unusedSize.ToString());
        Assert.True(size.Selected);
        Assert.Equal(0, result.Total);
    }

    /// <summary>
    /// בלי קטגוריה (עמוד המבצעים) אין מסנני מאפיינים: רק קטגוריה ראשית (T-15), מותג וטווח מחיר; בעמוד 2 אין מסננים.
    /// </summary>
    [Fact]
    public async Task WithoutCategory_OnlyCategoryBrandAndPrice_AndNoFacetsAfterFirstPage()
    {
        var sale = await GetAsync("onSale=true");
        var secondPage = await GetAsync("onSale=true&page=2");

        Assert.Equal(["category", "brand"], sale.Facets!.Select(f => f.Type));
        Assert.NotNull(sale.PriceRange);
        Assert.Null(secondPage.Facets);
        Assert.Null(secondPage.PriceRange);
    }
}
