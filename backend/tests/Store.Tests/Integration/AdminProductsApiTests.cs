using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Categories;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות רשימת המוצרים ופעולות Bulk בניהול (T-41, F26, R8, R9, D38) מול API ומסד אמיתיים. כל בדיקה יוצרת מוצרים משלה
/// עם מק"ט ייחודי, כדי לא לשנות את הקטלוג שבדיקות אחרות משתמשות בו.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminProductsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>קטלוג לדוגמה אם המסד ריק, דפדפן מנהלת, ותגית ייחודית למק"טים של הבדיקה.</summary>
    public async Task InitializeAsync()
    {
        await using (var db = fixture.CreateDbContext())
        {
            if (!await db.Products.AnyAsync())
            {
                await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
                fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();
            }
        }

        _admin = await fixture.CreateAdminClientAsync();
        _tag = "T" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>יוצר קטגוריה דרך ה-API.</summary>
    private async Task<AdminCategoryDto> CategoryAsync(string slug, int? parentId = null)
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/categories", new SaveCategoryRequest(parentId,
            $"קטגוריה {slug}", $"{slug}-{_tag.ToLowerInvariant()}", null, null, null, true, true, null, null, null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdminCategoryDto>())!;
    }

    /// <summary>
    /// מוצר עם וריאציות (מחיר ומלאי לכל אחת) ישירות במסד. stock = null: ייצור לפי הזמנה. מחזיר את המזהה.
    /// </summary>
    private async Task<int> ProductAsync(string suffix, int categoryId, decimal[] prices, int?[]? stocks = null,
        ProductStatus status = ProductStatus.Published, SaleType saleType = SaleType.Purchase, decimal? priceOption = null)
    {
        await using var db = fixture.CreateDbContext();
        var sku = $"{_tag}-{suffix}";
        var product = new Product
        {
            Sku = sku, NormalizedSku = sku, Slug = sku.ToLowerInvariant(), Name = $"מוצר {suffix} {_tag}",
            PrimaryCategoryId = categoryId, Status = status, SaleType = saleType, DeliveryFee = 100,
            Categories = [new ProductCategory { CategoryId = categoryId }],
            Variants = prices.Select((p, i) => new ProductVariant
            {
                Sku = $"{sku}-{i}", NormalizedSku = $"{sku}-{i}", Price = p, Stock = stocks?[i], SortOrder = i,
            }).ToList(),
        };
        if (priceOption is { } delta)
        {
            var option = await db.AttributeOptions.OrderBy(o => o.Id).FirstAsync();
            product.PriceOptions.Add(new ProductPriceOption { AttributeId = option.AttributeId, OptionId = option.Id, PriceDelta = delta });
        }

        product.RecalculateFromVariants();
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    /// <summary>עמוד הרשימה לפי ה-Query.</summary>
    private async Task<PagedResult<AdminProductListItemDto>> ListAsync(string query) =>
        (await _admin.GetFromJsonAsync<PagedResult<AdminProductListItemDto>>($"/api/admin/products?{query}"))!;

    /// <summary>המוצרים של הבדיקה ברשימה (חיפוש לפי תחילת המק"ט), לפי המזהה.</summary>
    private async Task<Dictionary<int, AdminProductListItemDto>> MineAsync() =>
        (await ListAsync($"q={_tag}&pageSize=100")).Items.ToDictionary(p => p.Id);

    /// <summary>שליחת פעולת Bulk על המוצרים, עם ה-RowVersion העדכני של כל אחד.</summary>
    private async Task<BulkUpdateResultDto> BulkAsync(string action, int[] ids, decimal? percent = null, int? categoryId = null)
    {
        var mine = await MineAsync();
        var items = ids.Select(id => new BulkProductItem(id, mine.TryGetValue(id, out var p) ? p.RowVersion : "AAAAAAAAAAA=")).ToList();
        var response = await _admin.PostAsJsonAsync("/api/admin/products/bulk",
            new BulkProductActionRequest(action, items, percent, categoryId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<BulkUpdateResultDto>())!;
    }

    /// <summary>
    /// הרשימה כוללת טיוטות ומוסתרים; חיפוש לפי תחילת מק"ט; סינון לפי קטגוריה (כולל תת-קטגוריה), סטטוס ומלאי; מיון לפי
    /// מחיר (מוצר "לפי הצעה" בסוף); מלאי כסכום הווריאציות עם מעקב. פרמטרים לא תקינים 400.
    /// </summary>
    [Fact]
    public async Task List_FiltersSortsAndShowsStock()
    {
        var root = await CategoryAsync("list-root");
        var child = await CategoryAsync("list-child", root.Id);
        var cheap = await ProductAsync("A", child.Id, [1000, 1200], [3, 4]);
        var pricey = await ProductAsync("B", root.Id, [5000], [null]);
        var draft = await ProductAsync("C", root.Id, [2000], [0], status: ProductStatus.Draft);
        var quote = await ProductAsync("D", root.Id, [100], [null], saleType: SaleType.Quote);

        var all = await ListAsync($"q={_tag}&sort=price&dir=asc");
        Assert.Equal([cheap, draft, pricey, quote], all.Items.Select(p => p.Id));
        var first = all.Items[0];
        Assert.Equal((7, false, 1000m, 1200m, true), (first.TrackedStock, first.HasMadeToOrder, first.MinPrice!.Value, first.MaxPrice!.Value, first.IsInStock));
        Assert.True(all.Items.Single(p => p.Id == pricey).HasMadeToOrder);
        Assert.Equal("Quote", all.Items.Single(p => p.Id == quote).SaleType);

        Assert.Equal([cheap], (await ListAsync($"q={_tag}&categoryId={child.Id}")).Items.Select(p => p.Id));
        Assert.Equal(4, (await ListAsync($"q={_tag}&categoryId={root.Id}")).Total);
        Assert.Equal([draft], (await ListAsync($"q={_tag}&status=Draft")).Items.Select(p => p.Id));
        Assert.Equal([draft], (await ListAsync($"q={_tag}&stock=outOfStock")).Items.Select(p => p.Id));
        Assert.Equal(3, (await ListAsync($"q={_tag}&status=Published")).Total);
        Assert.Equal([cheap], (await ListAsync($"q={_tag}-A")).Items.Select(p => p.Id));
        Assert.Equal(2, (await ListAsync($"q={_tag}&pageSize=2&page=2")).Items.Count);

        foreach (var bad in new[] { "status=Deleted", "stock=some", "sort=stock", "dir=up", "pageSize=101", $"categoryId={int.MaxValue}" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync($"/api/admin/products?{bad}")).StatusCode);
        }
    }

    /// <summary>
    /// שינוי מחיר באחוזים: כל הווריאציות, מחיר המבצע ואפשרות המחיר, מעוגלים לשקל. מוצר "לפי הצעה" invalid, מוצר
    /// שהשתנה conflict, ומוצר שלא קיים notFound, בלי לעצור את השאר.
    /// </summary>
    [Fact]
    public async Task Bulk_ChangePrice_PartialSuccess()
    {
        var category = await CategoryAsync("price");
        var product = await ProductAsync("P", category.Id, [3290, 4000], [5, 5], priceOption: 150);
        var quote = await ProductAsync("Q", category.Id, [100], saleType: SaleType.Quote);
        var stale = await ProductAsync("S", category.Id, [1000], [1]);
        var mine = await MineAsync();
        await using (var db = fixture.CreateDbContext())
        {
            await db.ProductVariants.Where(v => v.ProductId == product).ExecuteUpdateAsync(s => s.SetProperty(v => v.SalePrice, 3000m));
            await db.Products.Where(p => p.Id == stale).ExecuteUpdateAsync(s => s.SetProperty(p => p.Name, "שונה"));
        }

        var items = new[] { product, quote, stale, int.MaxValue }
            .Select(id => new BulkProductItem(id, mine.TryGetValue(id, out var p) ? p.RowVersion : "AAAAAAAAAAA=")).ToList();
        // ה-RowVersion של המוצר הראשון השתנה בעדכון מחיר המבצע: טוענים אותו מחדש, ורק הוא.
        items[0] = new BulkProductItem(product, (await MineAsync())[product].RowVersion);
        var response = await _admin.PostAsJsonAsync("/api/admin/products/bulk",
            new BulkProductActionRequest(BulkProductActions.ChangePrice, items, 10m, null));
        var result = (await response.Content.ReadFromJsonAsync<BulkUpdateResultDto>())!;

        Assert.Equal((1, 3), (result.Updated, result.Failed));
        Assert.Equal([BulkItemResults.Updated, BulkItemResults.Invalid, BulkItemResults.Conflict, BulkItemResults.NotFound],
            result.Results.Select(r => r.Result));

        await using (var db = fixture.CreateDbContext())
        {
            var variants = await db.ProductVariants.Where(v => v.ProductId == product).OrderBy(v => v.SortOrder)
                .Select(v => new { v.Price, v.SalePrice }).ToListAsync();
            Assert.Equal([3619m, 4400m], variants.Select(v => v.Price));
            Assert.Equal([3300m, 3300m], variants.Select(v => v.SalePrice!.Value));
            Assert.Equal(165m, await db.ProductPriceOptions.Where(o => o.ProductId == product).Select(o => o.PriceDelta).SingleAsync());
            var updated = await db.Products.SingleAsync(p => p.Id == product);
            // שתי הווריאציות במבצע של 3,300: המחיר המקורי בכרטיס הוא של זו עם החיסכון הגדול (4,400).
            Assert.Equal((3300m, 4400m), (updated.EffectiveMinPrice!.Value, updated.CompareAtPrice!.Value));
            Assert.False(string.IsNullOrEmpty(updated.UpdatedBy));
        }
    }

    /// <summary>מבצע לפי אחוז הנחה מכל וריאציה, וביטול המבצע; "לפי הצעה" לא מקבל מבצע.</summary>
    [Fact]
    public async Task Bulk_SetAndRemoveSale()
    {
        var category = await CategoryAsync("sale");
        var product = await ProductAsync("S", category.Id, [3290, 4500], [1, 1]);
        var quote = await ProductAsync("Q", category.Id, [100], saleType: SaleType.Quote);

        var set = await BulkAsync(BulkProductActions.SetSale, [product, quote], percent: 20);
        Assert.Equal([BulkItemResults.Updated, BulkItemResults.Invalid], set.Results.Select(r => r.Result));
        var listed = (await MineAsync())[product];
        Assert.Equal((true, 2632m), (listed.IsOnSale, listed.EffectiveMinPrice!.Value));

        var removed = await BulkAsync(BulkProductActions.RemoveSale, [product]);
        Assert.Equal(1, removed.Updated);
        listed = (await MineAsync())[product];
        Assert.Equal((false, 3290m), (listed.IsOnSale, listed.EffectiveMinPrice!.Value));
    }

    /// <summary>
    /// הוספה לקטגוריה (בלי כפילות), העברה (מחליפה הכול והופכת לראשית), והסרה: הקטגוריה האחרונה invalid, והסרת הראשית
    /// מעבירה את הראשית לקטגוריה שנשארה.
    /// </summary>
    [Fact]
    public async Task Bulk_Categories()
    {
        var first = await CategoryAsync("cat-a");
        var second = await CategoryAsync("cat-b");
        var third = await CategoryAsync("cat-c");
        var product = await ProductAsync("C", first.Id, [1000], [1]);

        Assert.Equal(1, (await BulkAsync(BulkProductActions.AddCategory, [product], categoryId: second.Id)).Updated);
        Assert.Equal(1, (await BulkAsync(BulkProductActions.AddCategory, [product], categoryId: second.Id)).Updated);
        Assert.Equal(1, (await BulkAsync(BulkProductActions.RemoveCategory, [product], categoryId: first.Id)).Updated);
        await using (var db = fixture.CreateDbContext())
        {
            Assert.Equal([second.Id], await db.ProductCategories.Where(c => c.ProductId == product).Select(c => c.CategoryId).ToListAsync());
            Assert.Equal(second.Id, await db.Products.Where(p => p.Id == product).Select(p => p.PrimaryCategoryId).SingleAsync());
        }

        var last = await BulkAsync(BulkProductActions.RemoveCategory, [product], categoryId: second.Id);
        Assert.Equal(BulkItemResults.Invalid, Assert.Single(last.Results).Result);

        Assert.Equal(1, (await BulkAsync(BulkProductActions.AddCategory, [product], categoryId: first.Id)).Updated);
        Assert.Equal(1, (await BulkAsync(BulkProductActions.MoveCategory, [product], categoryId: third.Id)).Updated);
        await using (var db = fixture.CreateDbContext())
        {
            Assert.Equal([third.Id], await db.ProductCategories.Where(c => c.ProductId == product).Select(c => c.CategoryId).ToListAsync());
            Assert.Equal(third.Id, await db.Products.Where(p => p.Id == product).Select(p => p.PrimaryCategoryId).SingleAsync());
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/admin/products/bulk",
            new BulkProductActionRequest(BulkProductActions.AddCategory, [new BulkProductItem(product, "AAAAAAAAAAA=")], null, int.MaxValue))).StatusCode);
    }

    /// <summary>הסתרה והצגה בין מוצג למוסתר; טיוטה לא משתנה (invalid), כי מפרסמים אותה מטופס העריכה.</summary>
    [Fact]
    public async Task Bulk_HideAndShow()
    {
        var category = await CategoryAsync("vis");
        var published = await ProductAsync("V", category.Id, [1000], [1]);
        var draft = await ProductAsync("D", category.Id, [1000], [1], status: ProductStatus.Draft);

        var hidden = await BulkAsync(BulkProductActions.Hide, [published, draft]);
        Assert.Equal([BulkItemResults.Updated, BulkItemResults.Invalid], hidden.Results.Select(r => r.Result));
        Assert.Equal("Hidden", hidden.Results[0].CurrentStatus);
        Assert.Equal("Hidden", (await MineAsync())[published].Status);

        var shown = await BulkAsync(BulkProductActions.Show, [published, draft]);
        Assert.Equal([BulkItemResults.Updated, BulkItemResults.Invalid], shown.Results.Select(r => r.Result));
        Assert.Equal("Published", (await MineAsync())[published].Status);
        Assert.Equal("Draft", (await MineAsync())[draft].Status);
    }

    /// <summary>
    /// מחיקה: המוצר, הווריאציות, התמונות והערכים נמחקים; השורה בסל נמחקת; פנייה על המוצר נשארת בלי הקישור; שורת הזמנה
    /// שומרת את השם ומאבדת רק את הקישור; המלצה עליו ממוצר אחר נמחקת; הכתובת, וגם Slug ישן שלו, מפנים לקטגוריה הראשית,
    /// ועמוד המוצר באתר מחזיר 301 לשם.
    /// </summary>
    [Fact]
    public async Task Bulk_Delete()
    {
        var category = await CategoryAsync("del");
        var doomed = await ProductAsync("X", category.Id, [1000], [1]);
        var other = await ProductAsync("O", category.Id, [1000], [1]);
        int orderItemId, leadId, cartId;
        var oldSlug = $"old-{_tag}".ToLowerInvariant();
        await using (var db = fixture.CreateDbContext())
        {
            var variantId = await db.ProductVariants.Where(v => v.ProductId == doomed).Select(v => v.Id).SingleAsync();
            var cart = new Cart { AnonymousToken = Guid.NewGuid(), Items = [new CartItem { VariantId = variantId, Quantity = 1 }] };
            var lead = new Lead { Type = LeadType.Question, ProductId = doomed, Name = "לקוח", Phone = "0501234567", ConsentAt = DateTime.UtcNow };
            var attribute = await db.Attributes.Where(a => a.DataType == AttributeDataType.Boolean).Select(a => a.Id).FirstAsync();
            db.AddRange(cart, lead,
                new ProductImage { ProductId = doomed, Url = "https://cdn.example.com/x.jpg", IsMain = true },
                new ProductAttributeValue { ProductId = doomed, AttributeId = attribute, BoolValue = true },
                new UrlRedirect { OldPath = ProductPaths.Of(oldSlug), NewPath = ProductPaths.Of($"{_tag}-X".ToLowerInvariant()), CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            (leadId, cartId) = (lead.Id, cart.Id);
            var orderId = await db.Orders.OrderBy(o => o.Id).Select(o => o.Id).FirstAsync();
            var item = new OrderItem
            {
                OrderId = orderId, ProductId = doomed, VariantId = variantId, NameSnapshot = "נמחק", SkuSnapshot = "X",
                UnitPrice = 1000, Quantity = 1, LineTotal = 1000,
            };
            db.OrderItems.Add(item);
            db.RelatedProducts.Add(new RelatedProduct { ProductId = other, RelatedProductId = doomed, Type = RelatedProductType.Similar });
            await db.SaveChangesAsync();
            orderItemId = item.Id;
        }

        var result = await BulkAsync(BulkProductActions.Delete, [doomed]);
        Assert.Equal(BulkItemResults.Deleted, Assert.Single(result.Results).Result);
        Assert.Equal(1, result.Updated);

        await using (var db = fixture.CreateDbContext())
        {
            Assert.False(await db.Products.AnyAsync(p => p.Id == doomed));
            Assert.False(await db.ProductVariants.AnyAsync(v => v.ProductId == doomed));
            Assert.False(await db.ProductImages.AnyAsync(i => i.ProductId == doomed));
            Assert.False(await db.ProductAttributeValues.AnyAsync(v => v.ProductId == doomed));
            Assert.False(await db.CartItems.AnyAsync(i => i.CartId == cartId));
            Assert.Null(await db.Leads.Where(l => l.Id == leadId).Select(l => l.ProductId).SingleAsync());
            Assert.Equal($"/category/{category.Path}", await db.UrlRedirects
                .Where(r => r.OldPath == ProductPaths.Of(oldSlug)).Select(r => r.NewPath).SingleAsync());
            var item = await db.OrderItems.SingleAsync(i => i.Id == orderItemId);
            Assert.Equal((null, null, "נמחק"), (item.ProductId, item.VariantId, item.NameSnapshot));
            Assert.False(await db.RelatedProducts.AnyAsync(r => r.ProductId == other));
            Assert.Equal($"/category/{category.Path}", await db.UrlRedirects
                .Where(r => r.OldPath == ProductPaths.Of($"{_tag}-X".ToLowerInvariant())).Select(r => r.NewPath).SingleAsync());
            db.OrderItems.Remove(item);
            await db.SaveChangesAsync();
        }

        Assert.Equal(BulkItemResults.NotFound, Assert.Single((await BulkAsync(BulkProductActions.Delete, [doomed])).Results).Result);

        using var site = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        foreach (var slug in new[] { $"{_tag}-X".ToLowerInvariant(), oldSlug })
        {
            var page = await site.GetAsync($"/api/products/{slug}");
            Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
            var body = await page.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal($"/category/{category.Path}", body.GetProperty("movedTo").GetString());
        }
    }

    /// <summary>בקשה לא תקינה כולה: 400 (פעולה לא מוכרת, יותר מ-100, כפולים, אחוז חסר או מיותר, קטגוריה מיותרת).</summary>
    [Fact]
    public async Task Bulk_InvalidRequest_Returns400()
    {
        var one = new List<BulkProductItem> { new(1, "AAAAAAAAAAA=") };
        foreach (var bad in new[]
                 {
                     new BulkProductActionRequest("archive", one, null, null),
                     new BulkProductActionRequest(BulkProductActions.Hide, [], null, null),
                     new BulkProductActionRequest(BulkProductActions.Hide,
                         Enumerable.Range(1, 101).Select(i => new BulkProductItem(i, "AAAAAAAAAAA=")).ToList(), null, null),
                     new BulkProductActionRequest(BulkProductActions.Hide, [one[0], one[0]], null, null),
                     new BulkProductActionRequest(BulkProductActions.ChangePrice, one, null, null),
                     new BulkProductActionRequest(BulkProductActions.ChangePrice, one, 0m, null),
                     new BulkProductActionRequest(BulkProductActions.SetSale, one, 99m, null),
                     new BulkProductActionRequest(BulkProductActions.Hide, one, 10m, null),
                     new BulkProductActionRequest(BulkProductActions.Hide, one, null, 5),
                     new BulkProductActionRequest(BulkProductActions.MoveCategory, one, null, null),
                     new BulkProductActionRequest(BulkProductActions.Hide, [new(1, "bad")], null, null),
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/admin/products/bulk", bad)).StatusCode);
        }
    }

    /// <summary>אורח 401 ולקוח 403, ברשימה וב-Bulk.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsJsonAsync("/api/admin/products/bulk",
            new BulkProductActionRequest(BulkProductActions.Hide, [new BulkProductItem(1, "AAAAAAAAAAA=")], null, null))).StatusCode);
    }
}
