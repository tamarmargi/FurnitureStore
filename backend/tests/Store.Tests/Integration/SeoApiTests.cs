using System.Net;
using System.Net.Http.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>מפת האתר והפניות 301 לקטגוריות שעברו (T-50, F36, D36).</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SeoApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 120, OrderCount = 10, LeadCount = 10 };
    private static readonly XNamespace Ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static bool _seeded;

    /// <summary>נתוני בדיקה פעם אחת לפני הבדיקה הראשונה במחלקה, ו-Cache נקי לפני כל בדיקה.</summary>
    public async Task InitializeAsync()
    {
        if (!_seeded)
        {
            await using var db = fixture.CreateDbContext();
            await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
            _seeded = true;
        }

        InvalidateCache();
    }

    /// <summary>מוחק את ההפניות שהבדיקות הוסיפו ומחזיר את עמוד התוכן לריק.</summary>
    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateDbContext();
        await db.UrlRedirects.Where(r => r.OldPath.StartsWith("/category/seo-test-")).ExecuteDeleteAsync();
        await db.ContentPages.Where(p => p.Slug == ContentPageSlugs.About).ExecuteUpdateAsync(s => s.SetProperty(p => p.Html, ""));
        InvalidateCache();
    }

    /// <summary>מנקה את ה-Cache של הקטלוג, כדי שהקריאה הבאה תראה את מה שבמסד.</summary>
    private void InvalidateCache() => fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();

    /// <summary>הכתובות שבמפת האתר, כפי שהיא מוגשת.</summary>
    private async Task<List<string>> GetSitemapLocationsAsync()
    {
        var response = await fixture.Factory.CreateClient().GetAsync("/api/sitemap.xml");
        response.EnsureSuccessStatusCode();
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync());
        return xml.Root!.Elements(Ns + "url").Select(u => u.Element(Ns + "loc")!.Value).ToList();
    }

    /// <summary>מוסיף הפניות של קטגוריות ישירות במסד, כמו ששינוי כתובת בניהול עושה.</summary>
    private async Task AddRedirectsAsync(params (string From, string To)[] redirects)
    {
        await using var db = fixture.CreateDbContext();
        db.UrlRedirects.AddRange(redirects.Select(r => new UrlRedirect
        {
            OldPath = "/category/" + r.From,
            NewPath = "/category/" + r.To,
            CreatedAt = DateTime.UtcNow,
        }));
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// במפה: דף הבית, אולם התצוגה, המבצעים, כל קטגוריה מוצגת, בדיוק המוצרים המפורסמים בקטגוריה מוצגת, ועמוד תוכן
    /// רק כשיש בו תוכן. כל כתובת מלאה, לפי כתובת האתר הציבורית.
    /// </summary>
    [Fact]
    public async Task Sitemap_ListsExactlyThePublicPages()
    {
        await using (var db = fixture.CreateDbContext())
        {
            await db.ContentPages.Where(p => p.Slug == ContentPageSlugs.About)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Html, "<p>אודות</p>"));
            await db.ContentPages.Where(p => p.Slug == ContentPageSlugs.Terms)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Html, ""));
        }

        var locations = await GetSitemapLocationsAsync();
        var tree = (await fixture.Factory.CreateClient().GetFromJsonAsync<List<CategoryTreeDto>>("/api/categories/tree"))!;
        var paths = locations.Select(l => l[ApiFixture.PublicBaseUrl.Length..]).ToList();

        Assert.All(locations, l => Assert.StartsWith(ApiFixture.PublicBaseUrl + "/", l));
        Assert.Equal(paths.Count, paths.Distinct().Count());
        Assert.Contains("/", paths);
        Assert.Contains("/store", paths);
        Assert.Contains("/contact", paths);
        Assert.Contains("/sale", paths);
        Assert.Contains("/page/about", paths);
        Assert.DoesNotContain("/page/terms", paths);
        var categoryPaths = tree.SelectMany(r => r.Children.Prepend(r)).Select(c => "/category/" + c.Path);
        Assert.All(categoryPaths, p => Assert.Contains(p, paths));

        await using var check = fixture.CreateDbContext();
        var visibleIds = tree.SelectMany(r => r.Children.Prepend(r)).Select(c => c.Id).ToList();
        var expectedProducts = await check.Products
            .Where(p => p.Status == ProductStatus.Published && p.Categories.Any(pc => visibleIds.Contains(pc.CategoryId)))
            .Select(p => "/product/" + p.Slug)
            .ToListAsync();
        Assert.NotEmpty(expectedProducts);
        Assert.Equal(expectedProducts.Order(), paths.Where(p => p.StartsWith("/product/")).Order());
    }

    /// <summary>שרשרת של שתי הפניות מסתיימת בקטגוריה מוצגת: מקבלים ישירות את הנתיב הסופי.</summary>
    [Fact]
    public async Task CategoryRedirect_FollowsTheChainToAVisibleCategory()
    {
        await AddRedirectsAsync(("seo-test-old", "seo-test-middle"), ("seo-test-middle", "bedroom/separate-beds"));

        var redirect = await fixture.Factory.CreateClient()
            .GetFromJsonAsync<CategoryRedirectDto>("/api/categories/redirect?path=SEO-TEST-OLD");

        Assert.Equal("bedroom/separate-beds", redirect!.Path);
    }

    /// <summary>כתובת של קטגוריה קיימת באותיות גדולות עוברת לכתובת באותיות קטנות.</summary>
    [Fact]
    public async Task CategoryRedirect_ExistingPathInCapitals_ReturnsLowercase()
    {
        var redirect = await fixture.Factory.CreateClient()
            .GetFromJsonAsync<CategoryRedirectDto>("/api/categories/redirect?path=Bedroom/Separate-Beds");

        Assert.Equal("bedroom/separate-beds", redirect!.Path);
    }

    /// <summary>שרשרת של 5 הפניות מגיעה ליעד; שרשרת של 6 ארוכה מדי ועונה 404.</summary>
    [Fact]
    public async Task CategoryRedirect_FollowsUpToFiveHops()
    {
        await AddRedirectsAsync(
            ("seo-test-h1", "seo-test-h2"), ("seo-test-h2", "seo-test-h3"), ("seo-test-h3", "seo-test-h4"),
            ("seo-test-h4", "seo-test-h5"), ("seo-test-h5", "seo-test-h6"), ("seo-test-h6", "bedroom"));
        var client = fixture.Factory.CreateClient();

        var fiveHops = await client.GetFromJsonAsync<CategoryRedirectDto>("/api/categories/redirect?path=seo-test-h2");
        var sixHops = await client.GetAsync("/api/categories/redirect?path=seo-test-h1");

        Assert.Equal("bedroom", fiveHops!.Path);
        Assert.Equal(HttpStatusCode.NotFound, sixHops.StatusCode);
    }

    /// <summary>הפניה לקטגוריה מוסתרת עונה 404, כך שהכתובת של קטגוריה מוסתרת לא נחשפת.</summary>
    [Fact]
    public async Task CategoryRedirect_ToAHiddenCategory_Returns404()
    {
        await AddRedirectsAsync(("seo-test-to-hidden", "bedroom/separate-beds"));
        await using var db = fixture.CreateDbContext();
        var hidden = await db.Categories.SingleAsync(c => c.Slug == "separate-beds" && c.Parent!.Slug == "bedroom");
        await db.Categories.Where(c => c.Id == hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, false));
        InvalidateCache();
        try
        {
            var response = await fixture.Factory.CreateClient().GetAsync("/api/categories/redirect?path=seo-test-to-hidden");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        finally
        {
            await db.Categories.Where(c => c.Id == hidden.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, true));
        }
    }

    /// <summary>מעגל, יעד שאינו קטגוריה מוצגת, קטגוריה שקיימת, או כתובת בלי הפניה: 404.</summary>
    [Theory]
    [InlineData("seo-test-loop-a")]
    [InlineData("seo-test-nowhere")]
    [InlineData("bedroom")]
    [InlineData("seo-test-unknown")]
    public async Task CategoryRedirect_WithoutAVisibleTarget_Returns404(string path)
    {
        await AddRedirectsAsync(("seo-test-loop-a", "seo-test-loop-b"), ("seo-test-loop-b", "seo-test-loop-a"),
            ("seo-test-nowhere", "no-such-category"));

        var response = await fixture.Factory.CreateClient().GetAsync($"/api/categories/redirect?path={path}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
