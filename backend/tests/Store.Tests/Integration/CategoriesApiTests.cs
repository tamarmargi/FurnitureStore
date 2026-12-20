using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>בדיקות עץ הקטגוריות ו"החל מ" מול נתוני בדיקה אמיתיים במסד.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class CategoriesApiTests(ApiFixture fixture)
{
    private static readonly SeedOptions Small = new() { ProductCount = 120, OrderCount = 10, LeadCount = 10 };

    /// <summary>יוצר נתוני בדיקה קטנים ומנקה את ה-Cache, כדי שהעץ ייטען מהנתונים החדשים.</summary>
    private async Task SeedAsync()
    {
        await using (var db = fixture.CreateDbContext())
        {
            await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
        }

        InvalidateCache();
    }

    /// <summary>מבטל את ה-Cache של הקטלוג בשרת הבדיקה, כמו ששמירת קטגוריה בניהול תעשה.</summary>
    private void InvalidateCache() => fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();

    /// <summary>קורא לעץ דרך ה-API.</summary>
    private async Task<List<CategoryTreeDto>> GetTreeAsync() =>
        (await fixture.Factory.CreateClient().GetFromJsonAsync<List<CategoryTreeDto>>("/api/categories/tree"))!;

    /// <summary>
    /// "החל מ" של כל קטגוריה, מחושב ישירות במסד: המחיר האפקטיבי הנמוך של מוצר מוצג לרכישה, בקטגוריה או בילדים שלה.
    /// </summary>
    private async Task<Dictionary<int, decimal?>> ExpectedFromPricesAsync()
    {
        await using var db = fixture.CreateDbContext();
        var links = await db.ProductCategories
            .Where(pc => pc.Product.Status == ProductStatus.Published && pc.Product.SaleType == SaleType.Purchase
                         && pc.Category.IsVisible && (pc.Category.Parent == null || pc.Category.Parent.IsVisible))
            .Select(pc => new { pc.CategoryId, pc.Category.ParentId, Price = pc.Product.EffectiveMinPrice })
            .ToListAsync();

        return await db.Categories
            .Select(c => c.Id)
            .ToDictionaryAsync(id => id, id => links
                .Where(l => l.CategoryId == id || l.ParentId == id)
                .Select(l => l.Price)
                .Min());
    }

    /// <summary>
    /// העץ תואם את מפת האתר: 10 קטגוריות ראשיות, נתיב "אב/בן", ו"החל מ" של כל צומת שווה לחישוב הישיר במסד.
    /// </summary>
    [Fact]
    public async Task Tree_MatchesSiteMapAndFromPrices()
    {
        await SeedAsync();

        var tree = await GetTreeAsync();
        var expected = await ExpectedFromPricesAsync();

        Assert.Equal(10, tree.Count);
        var bedroom = tree.Single(c => c.Slug == "bedroom");
        Assert.Contains(bedroom.Children, c => c.Path == "bedroom/separate-beds");
        Assert.All(tree.SelectMany(r => r.Children.Prepend(r)), node => Assert.Equal(expected[node.Id], node.FromPrice));
        Assert.All(tree, root => Assert.NotNull(root.FromPrice));
    }

    /// <summary>הבאנר והטקסט העליון של קטגוריה מגיעים בעץ, לראש עמוד הקטגוריה (T-21), וריקים כשלא מולאו.</summary>
    [Fact]
    public async Task Tree_IncludesBannerAndTopText()
    {
        await SeedAsync();
        await using (var db = fixture.CreateDbContext())
        {
            var bedroom = await db.Categories.SingleAsync(c => c.Slug == "bedroom" && c.ParentId == null);
            bedroom.BannerUrl = "/media/categories/bedroom-1600.webp";
            bedroom.TopText = "חדרי שינה באיכות שמחזיקה דור.";
            await db.SaveChangesAsync();
        }
        InvalidateCache();

        var tree = await GetTreeAsync();

        var node = tree.Single(c => c.Slug == "bedroom");
        Assert.Equal("/media/categories/bedroom-1600.webp", node.BannerUrl);
        Assert.Equal("חדרי שינה באיכות שמחזיקה דור.", node.TopText);
        Assert.Null(tree.Single(c => c.Slug == "dining").BannerUrl);
    }

    /// <summary>
    /// בדיקה עצמאית לסינון: מוצרי טיוטה, מוסתר ו"מחיר לפי הצעה" ב-1 ₪ לא משפיעים על "החל מ",
    /// ומוצר מוצג בקטגוריית נכד (רמה שלישית) כן נספר עד השורש.
    /// </summary>
    [Fact]
    public async Task FromPrice_IgnoresNonSellableProducts_AndIncludesGrandchildren()
    {
        await SeedAsync();
        await using (var db = fixture.CreateDbContext())
        {
            var chairs = await db.Categories.SingleAsync(c => c.Slug == "chairs");
            var grandchild = new Category { Name = "כסאות בר", Slug = $"bar-chairs-{Guid.NewGuid():N}", ParentId = chairs.Id };
            db.Categories.Add(grandchild);
            await db.SaveChangesAsync();

            db.Products.AddRange(
                TestProduct("DRAFT", chairs.Id, ProductStatus.Draft, SaleType.Purchase, 1),
                TestProduct("HIDDEN", chairs.Id, ProductStatus.Hidden, SaleType.Purchase, 1),
                TestProduct("QUOTE", chairs.Id, ProductStatus.Published, SaleType.Quote, 1),
                TestProduct("BAR", grandchild.Id, ProductStatus.Published, SaleType.Purchase, 5));
            await db.SaveChangesAsync();
        }

        InvalidateCache();
        var dining = (await GetTreeAsync()).Single(c => c.Slug == "dining");
        var chairsNode = dining.Children.Single(c => c.Slug == "chairs");

        Assert.Equal(5m, dining.FromPrice);
        Assert.Equal(5m, chairsNode.FromPrice);
        Assert.Equal(5m, Assert.Single(chairsNode.Children).FromPrice);
        Assert.StartsWith("dining/chairs/bar-chairs-", chairsNode.Children[0].Path);
    }

    /// <summary>מוצר בדיקה עם וריאציה אחת במחיר הנתון, משויך לקטגוריה אחת.</summary>
    private static Product TestProduct(string code, int categoryId, ProductStatus status, SaleType saleType, decimal price)
    {
        var sku = $"TEST-{code}-{Guid.NewGuid():N}"[..30];
        var product = new Product
        {
            Sku = sku,
            NormalizedSku = sku.ToUpperInvariant(),
            Slug = sku.ToLowerInvariant(),
            Name = $"מוצר בדיקה {code}",
            PrimaryCategoryId = categoryId,
            Status = status,
            SaleType = saleType,
            Categories = [new ProductCategory { CategoryId = categoryId }],
            Variants = [new ProductVariant { Sku = sku + "-1", NormalizedSku = sku.ToUpperInvariant() + "-1", Price = price }],
        };
        product.RecalculateFromVariants();
        return product;
    }

    /// <summary>
    /// קטגוריה מוסתרת יוצאת מהעץ, והמחירים שלה לא נספרים ב"החל מ" של האב. השינוי נראה רק אחרי ביטול ה-Cache.
    /// </summary>
    [Fact]
    public async Task HiddenCategory_IsRemovedAfterCacheInvalidation()
    {
        await SeedAsync();
        var before = await GetTreeAsync();
        var cheapestChild = before.Single(c => c.Slug == "bedroom").Children.MinBy(c => c.FromPrice)!;

        await using (var db = fixture.CreateDbContext())
        {
            await db.Categories.Where(c => c.Id == cheapestChild.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.IsVisible, false));
        }

        var cached = await GetTreeAsync();
        InvalidateCache();
        var after = await GetTreeAsync();
        var expected = await ExpectedFromPricesAsync();

        Assert.Contains(cached.Single(c => c.Slug == "bedroom").Children, c => c.Id == cheapestChild.Id);
        var bedroom = after.Single(c => c.Slug == "bedroom");
        Assert.DoesNotContain(bedroom.Children, c => c.Id == cheapestChild.Id);
        Assert.Equal(expected[bedroom.Id], bedroom.FromPrice);
    }
}
