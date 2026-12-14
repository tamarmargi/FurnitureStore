using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.BL.Mapping;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>בדיקות עמוד המבצעים (T-15, F05, F08): מחיר מקורי וחיסכון בכרטיס, ומסנן הקטגוריות עם הספירות.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SalesApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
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

        fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();
        _seeded = true;
    }

    /// <summary>הבדיקות לא משנות נתונים.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>רשימת המוצרים עם ה-Query String שקיבל.</summary>
    private async Task<ProductListDto> GetAsync(string query) =>
        (await fixture.Factory.CreateClient().GetFromJsonAsync<ProductListDto>($"/api/products?{query}"))!;

    /// <summary>
    /// כל כרטיס בעמוד המבצעים במבצע, ובכרטיס עם מחיר מקורי, המחיר המקורי גבוה מהמחיר בפועל והחיסכון הוא ההפרש.
    /// הכמות זהה למספר המוצרים המוצגים עם מחיר מבצע במסד.
    /// </summary>
    [Fact]
    public async Task SalesPage_CardsShowOriginalPriceAndSavings()
    {
        var result = await GetAsync("onSale=true&pageSize=48");

        await using var db = fixture.CreateDbContext();
        var expected = await db.Products.CountAsync(p => p.Status == ProductStatus.Published && p.MinSalePrice != null
            && p.Categories.Any(pc => pc.Category.IsVisible
                                      && (pc.Category.Parent == null || pc.Category.Parent.IsVisible)
                                      && (pc.Category.Parent!.Parent == null || pc.Category.Parent.Parent.IsVisible)));
        Assert.Equal(expected, result.Total);
        Assert.All(result.Items, i => Assert.True(i.IsOnSale));

        var withOriginal = result.Items.Where(i => i.CompareAtPrice is not null).ToList();
        Assert.NotEmpty(withOriginal);
        Assert.All(withOriginal, i =>
        {
            Assert.True(i.CompareAtPrice > i.Price);
            Assert.Equal(i.CompareAtPrice - i.Price, i.Savings);
        });
        Assert.All(result.Items.Where(i => i.CompareAtPrice is null), i => Assert.Null(i.Savings));
    }

    /// <summary>
    /// מסנן הקטגוריות בעמוד המבצעים: הספירה של כל קטגוריה ראשית שווה לתוצאה כשבוחרים בה, והיא נשארת גם אחרי
    /// שבוחרים קטגוריה (כדי לעבור לחדר אחר), עם הקטגוריה שנבחרה מסומנת.
    /// </summary>
    [Fact]
    public async Task SalesPage_CategoryFacetCountsMatchResults()
    {
        var all = await GetAsync("onSale=true");
        var facet = all.Facets!.Single(f => f.Code == FacetMapping.CategoryCode);

        Assert.Equal("category", facet.Type);
        Assert.NotEmpty(facet.Values);
        foreach (var value in facet.Values)
        {
            var selected = await GetAsync($"onSale=true&category={Uri.EscapeDataString(value.Value)}");
            Assert.Equal(value.Count, selected.Total);

            var again = selected.Facets!.Single(f => f.Code == FacetMapping.CategoryCode);
            Assert.Equal(facet.Values.Select(v => (v.Value, v.Count)), again.Values.Select(v => (v.Value, v.Count)));
            Assert.Equal([value.Value], again.Values.Where(v => v.Selected).Select(v => v.Value));
        }
    }

    /// <summary>
    /// בחירת תת-קטגוריה מסמנת את הקטגוריה הראשית שלה, והספירות לא משתנות (הן בלי מסנן הקטגוריה).
    /// </summary>
    [Fact]
    public async Task SalesPage_SubcategoryMarksItsRoot()
    {
        var all = await GetAsync("onSale=true");
        var counts = all.Facets!.Single(f => f.Code == FacetMapping.CategoryCode).Values.Select(v => (v.Value, v.Count)).ToList();

        var result = await GetAsync("onSale=true&category=bedroom/separate-beds");

        var facet = result.Facets!.Single(f => f.Code == FacetMapping.CategoryCode);
        Assert.Equal(counts, facet.Values.Select(v => (v.Value, v.Count)));
        Assert.Equal(["bedroom"], facet.Values.Where(v => v.Selected).Select(v => v.Value));
    }

    /// <summary>
    /// עם מסנן נוסף (מותג), הספירה של כל קטגוריה מכבדת אותו: היא שווה לתוצאה כשבוחרים בקטגוריה עם אותו מסנן.
    /// </summary>
    [Fact]
    public async Task SalesPage_CategoryCountsRespectOtherFilters()
    {
        var all = await GetAsync("onSale=true");
        var brand = all.Facets!.Single(f => f.Code == FacetMapping.BrandCode).Values[0].Value;
        var byBrand = await GetAsync($"onSale=true&brand={brand}");
        var facet = byBrand.Facets!.Single(f => f.Code == FacetMapping.CategoryCode);

        Assert.True(byBrand.Total < all.Total);
        foreach (var value in facet.Values)
        {
            var selected = await GetAsync($"onSale=true&brand={brand}&category={Uri.EscapeDataString(value.Value)}");
            Assert.Equal(value.Count, selected.Total);
        }
    }

    /// <summary>מסנן הקטגוריות מוצג רק בעמוד המבצעים, לא בעמוד קטגוריה רגיל.</summary>
    [Fact]
    public async Task CategoryFacet_OnlyOnSalesPage()
    {
        var category = await GetAsync("category=bedroom");

        Assert.DoesNotContain(category.Facets!, f => f.Code == FacetMapping.CategoryCode);
    }
}
