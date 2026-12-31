using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>בדיקות עמוד המוצר (T-14, R3) מול נתוני בדיקה: התוכן מול המסד, 404 עם מוצרים דומים, והפניות 301.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class ProductPageApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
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

    /// <summary>כל בדיקה שמשנה נתונים מחזירה אותם כמו שהיו.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>לקוח שלא עוקב אחרי הפניות, כדי לבדוק את ה-301 עצמו.</summary>
    private HttpClient Client() =>
        fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    /// <summary>עמוד המוצר, כשמצפים ל-200.</summary>
    private async Task<ProductDetailsDto> GetAsync(string slug) =>
        (await Client().GetFromJsonAsync<ProductDetailsDto>($"/api/products/{Uri.EscapeDataString(slug)}"))!;

    /// <summary>כרטיסי המוצרים מהעמוד הראשון של הרשימה (מוצרים מוצגים בלבד).</summary>
    private async Task<IReadOnlyList<ProductCardDto>> ListAsync(string query) =>
        (await Client().GetFromJsonAsync<ProductListDto>($"/api/products?pageSize=48&{query}"))!.Items;

    /// <summary>
    /// מטריצת הווריאציות זהה למסד: כל הווריאציות (גם אלה שאזלו), הזמינות של כל אחת, והזמינות של כל ערך לפי
    /// הווריאציות שאפשר לקנות. המחיר ברמת המוצר זהה לכרטיס, ופירורי הלחם מסתיימים בקטגוריה הראשית.
    /// </summary>
    [Fact]
    public async Task PublishedProducts_MatchDatabase()
    {
        var cards = (await ListAsync("")).Where(c => !c.IsPriceOnRequest).Take(10).ToList();
        await using var db = fixture.CreateDbContext();

        foreach (var card in cards)
        {
            var dto = await GetAsync(card.Slug);
            var product = await db.Products
                .Include(p => p.Variants).ThenInclude(v => v.AttributeValues)
                .Include(p => p.Images)
                .SingleAsync(p => p.Id == card.Id);

            Assert.Equal((card.MinPrice, card.MaxPrice, card.Price), (dto.MinPrice, dto.MaxPrice, dto.Price));
            Assert.Equal(product.PrimaryCategoryId, dto.Breadcrumbs[^1].Id);
            Assert.Equal(product.CareInstructions, dto.CareInstructions);
            Assert.Equal(product.Images.Count, dto.Images.Count);
            Assert.True(dto.Images[0].IsMain);

            Assert.Equal(product.Variants.Select(v => v.Id).Order(), dto.Variants.Select(v => v.Id).Order());
            foreach (var variant in product.Variants)
            {
                var matrix = dto.Variants.Single(v => v.Id == variant.Id);
                Assert.Equal(variant.IsPurchasable, matrix.IsAvailable);
                Assert.Equal(variant.AttributeValues.Select(a => a.OptionId).Order(), matrix.OptionIds.Order());
                Assert.Equal(variant.SalePrice ?? variant.Price, matrix.Price);
            }

            var availableOptions = product.Variants.Where(v => v.IsPurchasable)
                .SelectMany(v => v.AttributeValues).Select(a => a.OptionId).ToHashSet();
            Assert.All(dto.VariantAttributes.SelectMany(a => a.Options),
                o => Assert.Equal(availableOptions.Contains(o.Id), o.IsAvailable));
        }
    }

    /// <summary>
    /// המפרט מציג רק מאפיינים שהקטגוריה מסמנת "מוצג במפרט", עם ערך לא ריק, ומוצר בקטגוריה עם מאפיינים כאלה מקבל מפרט.
    /// </summary>
    [Fact]
    public async Task Specs_OnlyShownAttributes()
    {
        await using var db = fixture.CreateDbContext();
        var product = await db.Products
            .Where(p => p.Status == ProductStatus.Published
                        && p.AttributeValues.Any(v => p.PrimaryCategory.CategoryAttributes
                            .Any(ca => ca.AttributeId == v.AttributeId && ca.ShowInSpecs)))
            .OrderBy(p => p.Id)
            .FirstAsync();
        var shown = await db.CategoryAttributes
            .Where(ca => ca.ShowInSpecs)
            .Select(ca => ca.Attribute.Code)
            .Distinct()
            .ToListAsync();

        var dto = await GetAsync(product.Slug);

        Assert.NotEmpty(dto.Specs);
        Assert.All(dto.Specs, s =>
        {
            Assert.Contains(s.Code, shown);
            Assert.False(string.IsNullOrWhiteSpace(s.Value));
        });
    }

    /// <summary>
    /// מוצרים קשורים (F12): "השלימו את החדר" = רק מה שנבחר בניהול, בסדר שנקבע, בלי מוצר מוסתר; "מוצרים דומים" = מה
    /// שנבחר קודם, ואחריו השלמה מהקטגוריה עד 8, בלי המוצר עצמו ובלי כפילויות.
    /// </summary>
    [Fact]
    public async Task RelatedProducts_CuratedFirstAndFilledFromCategory()
    {
        await using var db = fixture.CreateDbContext();
        var published = await db.Products.Where(p => p.Status == ProductStatus.Published && p.SaleType == SaleType.Purchase
                && !db.RelatedProducts.Any(r => r.ProductId == p.Id))
            .OrderBy(p => p.Id).Select(p => new { p.Id, p.Slug }).Take(4).ToListAsync();
        var hidden = await db.Products.Where(p => p.Status == ProductStatus.Hidden).Select(p => p.Id).FirstAsync();
        var (main, complete, similar, other) = (published[0], published[1], published[2], published[3]);
        var links = new List<RelatedProduct>
        {
            new() { ProductId = main.Id, RelatedProductId = other.Id, Type = RelatedProductType.Complete, SortOrder = 0 },
            new() { ProductId = main.Id, RelatedProductId = complete.Id, Type = RelatedProductType.Complete, SortOrder = 1 },
            new() { ProductId = main.Id, RelatedProductId = hidden, Type = RelatedProductType.Complete, SortOrder = 2 },
            new() { ProductId = main.Id, RelatedProductId = similar.Id, Type = RelatedProductType.Similar, SortOrder = 0 },
        };
        db.RelatedProducts.AddRange(links);
        await db.SaveChangesAsync();
        try
        {
            var dto = await GetAsync(main.Slug);

            Assert.Equal([other.Id, complete.Id], dto.CompleteTheRoom.Select(c => c.Id));
            Assert.Equal(similar.Id, dto.SimilarProducts[0].Id);
            Assert.InRange(dto.SimilarProducts.Count, 2, 8);
            Assert.DoesNotContain(dto.SimilarProducts, c => c.Id == main.Id || c.Id == other.Id || c.Id == complete.Id);
            Assert.Equal(dto.SimilarProducts.Count, dto.SimilarProducts.Select(c => c.Id).Distinct().Count());
        }
        finally
        {
            db.RelatedProducts.RemoveRange(links);
            await db.SaveChangesAsync();
        }
    }

    /// <summary>מוצר "מחיר לפי הצעה": אין מחירים בעמוד.</summary>
    [Fact]
    public async Task QuoteProduct_HasNoPrices()
    {
        await using var db = fixture.CreateDbContext();
        var slug = await db.Products
            .Where(p => p.Status == ProductStatus.Published && p.SaleType == SaleType.Quote)
            .OrderBy(p => p.Id)
            .Select(p => p.Slug)
            .FirstAsync();

        var dto = await GetAsync(slug);

        Assert.True(dto.IsPriceOnRequest);
        Assert.Null(dto.MinPrice ?? dto.MaxPrice ?? dto.Price);
        Assert.All(dto.Variants, v => Assert.Null(v.RegularPrice ?? v.Price ?? v.Savings));
        Assert.All(dto.PriceOptions.SelectMany(g => g.Options), o => Assert.Null(o.PriceDelta));
        Assert.All(dto.Addons, a => Assert.Null(a.PriceDelta));
    }

    /// <summary>
    /// מוצר מוסתר או טיוטה: 404 בפורמט ProblemDetails עם "המוצר אינו זמין", ומוצרים דומים מוצגים מאותה קטגוריה.
    /// </summary>
    [Theory]
    [InlineData(ProductStatus.Hidden)]
    [InlineData(ProductStatus.Draft)]
    public async Task NotPublished_Returns404WithSimilar(ProductStatus status)
    {
        await using var db = fixture.CreateDbContext();
        var product = await db.Products.Where(p => p.Status == status).OrderBy(p => p.Id).FirstAsync();

        var response = await Client().GetAsync($"/api/products/{product.Slug}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("המוצר אינו זמין.", body.GetProperty("title").GetString());

        var similar = body.GetProperty("similarProducts").Deserialize<List<ProductCardDto>>(Json)!;
        Assert.InRange(similar.Count, 1, 8);
        var categoryId = product.PrimaryCategoryId;
        var ids = similar.Select(s => s.Id).ToList();
        var matching = await db.Products.CountAsync(p => ids.Contains(p.Id)
            && p.Status == ProductStatus.Published
            && p.Categories.Any(c => c.CategoryId == categoryId || c.Category.ParentId == categoryId));
        Assert.Equal(similar.Count, matching);
    }

    /// <summary>Slug שלא קיים ולא הופנה: 404 בלי מוצרים דומים, כי הקטגוריה לא ידועה.</summary>
    [Theory]
    [InlineData("no-such-product")]
    [InlineData("%D7%9E%D7%99%D7%98%D7%94")]
    public async Task UnknownSlug_Returns404WithoutSimilar(string slug)
    {
        var response = await Client().GetAsync($"/api/products/{slug}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, body.GetProperty("similarProducts").GetArrayLength());
    }

    /// <summary>Slug ארוך מהעמודה במסד: 404, בלי לפנות למסד.</summary>
    [Fact]
    public async Task TooLongSlug_Returns404()
    {
        var response = await Client().GetAsync($"/api/products/{new string('a', 201)}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /// <summary>
    /// Slug ישן: 301 ישירות לכתובת הסופית, גם דרך שרשרת הפניות (old-a → old-b → המוצר), כדי שלא יהיו כמה קפיצות.
    /// </summary>
    [Fact]
    public async Task OldSlug_Redirects301ToFinalSlug()
    {
        var card = (await ListAsync("")).First();
        await AddRedirectsAsync(("old-a", "/product/old-b"), ("old-b", $"/product/{card.Slug}"));

        try
        {
            foreach (var old in new[] { "old-a", "old-b", "OLD-A" })
            {
                var response = await Client().GetAsync($"/api/products/{old}");
                Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
                Assert.Equal($"/api/products/{card.Slug}", response.Headers.Location?.OriginalString);
            }
        }
        finally
        {
            await RemoveRedirectsAsync();
        }
    }

    /// <summary>
    /// הפניה שלא מגיעה למוצר מוצג: 404 בלי Location, כדי לא לחשוף Slug של מוצר מוסתר ולא ליצור לולאת הפניות.
    /// מקרים: יעד שלא קיים, יעד שאינו מוצר או קטגוריה, מעגל, ומוצר מוסתר. הפניה לקטגוריה (מוצר שנמחק, D38) מחזירה 404
    /// עם movedTo = כתובת הקטגוריה באתר, והאתר מפנה אליה (D51).
    /// </summary>
    [Fact]
    public async Task BrokenRedirects_Return404()
    {
        await using var db = fixture.CreateDbContext();
        var hidden = await db.Products.Where(p => p.Status == ProductStatus.Hidden).OrderBy(p => p.Id).Select(p => p.Slug).FirstAsync();
        await AddRedirectsAsync(
            ("old-missing", "/product/no-such-product"),
            ("old-category", "/category/bedroom"),
            ("old-other", "/about"),
            ("old-loop-a", "/product/old-loop-b"),
            ("old-loop-b", "/product/old-loop-a"),
            ("old-hidden", $"/product/{hidden}"));

        try
        {
            foreach (var old in new[] { "old-missing", "old-other", "old-loop-a", "old-hidden" })
            {
                var response = await Client().GetAsync($"/api/products/{old}");
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
                Assert.Null(response.Headers.Location);
            }

            var category = await Client().GetAsync("/api/products/old-category");
            Assert.Equal(HttpStatusCode.NotFound, category.StatusCode);
            Assert.Null(category.Headers.Location);
            var body = await category.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("/category/bedroom", body.GetProperty("movedTo").GetString());
        }
        finally
        {
            await RemoveRedirectsAsync();
        }
    }

    /// <summary>
    /// מוצר מפורסם שכל הקטגוריות שלו מוסתרות, גם אם הקטגוריה הראשית מוצגת: 404, כמו ברשימה. בסוף הנתונים חוזרים.
    /// </summary>
    [Fact]
    public async Task ProductOnlyInHiddenCategory_Returns404()
    {
        var card = (await ListAsync("")).First();
        await using var db = fixture.CreateDbContext();
        var product = await db.Products.Include(p => p.Categories).SingleAsync(p => p.Id == card.Id);
        var original = product.Categories.Select(c => c.CategoryId).ToList();
        var other = await db.Categories
            .Where(c => c.ParentId != null && !original.Contains(c.Id))
            .OrderBy(c => c.Id)
            .FirstAsync();

        await db.ProductCategories.Where(pc => pc.ProductId == card.Id).ExecuteDeleteAsync();
        db.ProductCategories.Add(new ProductCategory { ProductId = card.Id, CategoryId = other.Id });
        await db.SaveChangesAsync();
        await db.Categories.Where(c => c.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, false));
        InvalidateCache();

        try
        {
            var response = await Client().GetAsync($"/api/products/{card.Slug}");
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        finally
        {
            await db.Categories.Where(c => c.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, true));
            await db.ProductCategories.Where(pc => pc.ProductId == card.Id).ExecuteDeleteAsync();
            db.ChangeTracker.Clear();
            db.ProductCategories.AddRange(original.Select(id => new ProductCategory { ProductId = card.Id, CategoryId = id }));
            await db.SaveChangesAsync();
            InvalidateCache();
        }
    }

    /// <summary>כמות המלאי לא נחשפת בשום מקום בתשובה, רק זמין/אזל וייצור לפי הזמנה.</summary>
    [Fact]
    public async Task Response_HasNoStockQuantity()
    {
        var card = (await ListAsync("")).First();

        var json = await Client().GetFromJsonAsync<JsonElement>($"/api/products/{card.Slug}");

        Assert.DoesNotContain(PropertyNames(json), name => name.Contains("stock", StringComparison.OrdinalIgnoreCase)
                                                           && name != "isInStock");
    }

    /// <summary>כל שמות השדות בכל רמה של ה-JSON.</summary>
    private static IEnumerable<string> PropertyNames(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => PropertyNames(p.Value).Prepend(p.Name)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(PropertyNames),
        _ => [],
    };

    /// <summary>מוסיף הפניות מ-/product/{old} ליעד שקיבל.</summary>
    private async Task AddRedirectsAsync(params (string Old, string NewPath)[] redirects)
    {
        await using var db = fixture.CreateDbContext();
        db.UrlRedirects.AddRange(redirects.Select(r =>
            new UrlRedirect { OldPath = $"/product/{r.Old}", NewPath = r.NewPath, CreatedAt = DateTime.UtcNow }));
        await db.SaveChangesAsync();
    }

    /// <summary>מוחק את ההפניות שהבדיקות הוסיפו.</summary>
    private async Task RemoveRedirectsAsync()
    {
        await using var db = fixture.CreateDbContext();
        await db.UrlRedirects.Where(r => r.OldPath.StartsWith("/product/old-")).ExecuteDeleteAsync();
    }

    /// <summary>מבטל את ה-Cache של הקטלוג בשרת הבדיקה.</summary>
    private void InvalidateCache() => fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();

    /// <summary>Slug באותיות גדולות: 301 לכתובת המדויקת, כדי שלכל מוצר תהיה כתובת אחת.</summary>
    [Fact]
    public async Task DifferentCase_RedirectsToCanonicalSlug()
    {
        var card = (await ListAsync("")).First();

        var response = await Client().GetAsync($"/api/products/{card.Slug.ToUpperInvariant()}");

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal($"/api/products/{card.Slug}", response.Headers.Location?.OriginalString);
    }
}
