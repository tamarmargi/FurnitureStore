using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Categories;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות ניהול הקטגוריות (T-43, F27, D36) מול API ומסד אמיתיים: יצירה עד 3 רמות, כתובת ייחודית אצל אותו אב, העברה
/// ושינוי כתובת עם הפניות 301, 409, מחיקה עם העברת מוצרים ותתי-קטגוריות, סדר, עדכון העץ באתר, והרשאות.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminCategoriesApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>קטלוג לדוגמה אם המסד ריק, דפדפן מנהלת, ותגית ייחודית לכתובות של הבדיקה.</summary>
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
        _tag = Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>בקשת שמירה עם ערכי ברירת מחדל.</summary>
    private static SaveCategoryRequest Request(string slug, int? parentId = null, string? rowVersion = null,
        bool isVisible = true) =>
        new(parentId, $"קטגוריה {slug}", slug, null, null, null, isVisible, true, 0, null, null, rowVersion);

    /// <summary>יוצר קטגוריה ומחזיר אותה. slug מקבל את התגית של הבדיקה כדי לא להתנגש בבדיקות אחרות.</summary>
    private async Task<AdminCategoryDto> CreateAsync(string slug, int? parentId = null, bool isVisible = true)
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/categories", Request($"{slug}-{_tag}", parentId, isVisible: isVisible));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdminCategoryDto>())!;
    }

    /// <summary>שמירת קטגוריה קיימת.</summary>
    private Task<HttpResponseMessage> UpdateAsync(AdminCategoryDto c, int? parentId, string? slug = null, bool isVisible = true) =>
        _admin.PutAsJsonAsync($"/api/admin/categories/{c.Id}",
            Request(slug ?? c.Slug, parentId, c.RowVersion, isVisible) with { Name = c.Name });

    /// <summary>קטגוריה לפי מזהה, דרך ה-API.</summary>
    private async Task<AdminCategoryDto> GetAsync(int id) =>
        (await _admin.GetFromJsonAsync<AdminCategoryDto>($"/api/admin/categories/{id}"))!;

    /// <summary>ההפניה שנשמרה מהכתובת הישנה, או null.</summary>
    private async Task<string?> RedirectOfAsync(string oldPath)
    {
        await using var db = fixture.CreateDbContext();
        return await db.UrlRedirects.Where(r => r.OldPath == oldPath).Select(r => r.NewPath).FirstOrDefaultAsync();
    }

    /// <summary>
    /// כתובת מוצעת מהשם: התעתיק, ואם הוא תפוס אצל אותו אב הסיומת הפנויה הראשונה. הקטגוריה שעורכים לא נחשבת תפוסה, אצל אב
    /// אחר הכתובת פנויה, ושם בלי אף תו מתאים מקבל "category". כתובת באורך המרבי מתקצרת כדי שהסיומת תיכנס.
    /// </summary>
    [Fact]
    public async Task SuggestSlug_PicksAFreeAddressUnderTheSameParent()
    {
        var root = await CreateAsync("root");
        var child = await CreateAsync("child", root.Id);

        // הכתובת שהשרת מציע לשם, אצל האב הנתון.
        async Task<string> SuggestAsync(string name, int? parentId, int? excludeId = null)
        {
            var query = $"/api/admin/categories/slug?name={Uri.EscapeDataString(name)}"
                        + (parentId is null ? "" : $"&parentId={parentId}") + (excludeId is null ? "" : $"&excludeId={excludeId}");
            return (await _admin.GetFromJsonAsync<JsonElement>(query)).GetProperty("slug").GetString()!;
        }

        Assert.Equal($"{child.Slug}-2", await SuggestAsync($"Child {_tag}", root.Id));
        Assert.Equal(child.Slug, await SuggestAsync($"Child {_tag}", root.Id, child.Id));
        Assert.Equal(child.Slug, await SuggestAsync($"Child {_tag}", child.Id));
        Assert.Equal("category", await SuggestAsync("!!!", root.Id));

        // "category" תפוס, וכתובת באורך המרבי מקבלת סיומת בלי לעבור אותו.
        Assert.Equal(HttpStatusCode.Created, (await _admin.PostAsJsonAsync("/api/admin/categories", Request("category", root.Id))).StatusCode);
        Assert.Equal("category-2", await SuggestAsync("!!!", root.Id));
        var longest = new string('a', 91) + "-" + _tag;
        Assert.Equal(HttpStatusCode.Created, (await _admin.PostAsJsonAsync("/api/admin/categories", Request(longest, root.Id))).StatusCode);
        var suggested = await SuggestAsync(longest, root.Id);
        Assert.Equal(new string('a', 91) + "-" + _tag[..6] + "-2", suggested);
        Assert.True(suggested.Length <= 100);
    }

    /// <summary>
    /// עד 3 רמות; רמה רביעית 422. כתובת תפוסה אצל אותו אב 422, ואצל אב אחר מותרת. אותיות גדולות נשמרות כקטנות; כתובת
    /// עם רווח או עברית 400.
    /// </summary>
    [Fact]
    public async Task Create_EnforcesDepthAndUniqueSlugs()
    {
        var root = await CreateAsync("root");
        var child = await CreateAsync("child", root.Id);
        var grandchild = await CreateAsync("leaf", child.Id);
        Assert.Equal($"root-{_tag}/child-{_tag}/leaf-{_tag}", grandchild.Path);

        var tooDeep = await _admin.PostAsJsonAsync("/api/admin/categories", Request($"deep-{_tag}", grandchild.Id));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooDeep.StatusCode);

        var taken = await _admin.PostAsJsonAsync("/api/admin/categories", Request(child.Slug, root.Id));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, taken.StatusCode);
        Assert.Contains("Slug", await taken.Content.ReadAsStringAsync());

        var elsewhere = await _admin.PostAsJsonAsync("/api/admin/categories", Request(child.Slug, grandchild.ParentId == child.Id ? child.Id : null));
        Assert.Equal(HttpStatusCode.Created, elsewhere.StatusCode);

        var upper = await _admin.PostAsJsonAsync("/api/admin/categories", Request($"Upper-{_tag}", root.Id));
        Assert.Equal($"upper-{_tag}", (await upper.Content.ReadFromJsonAsync<AdminCategoryDto>())!.Slug);

        foreach (var bad in new[] { "living room", "סלון", "a--b", "-a", "" })
        {
            Assert.Equal(HttpStatusCode.BadRequest,
                (await _admin.PostAsJsonAsync("/api/admin/categories", Request(bad))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await _admin.PostAsJsonAsync("/api/admin/categories", Request($"x-{_tag}", int.MaxValue))).StatusCode);
    }

    /// <summary>
    /// שינוי כתובת והעברה לאב אחר רושמים הפניה 301 לכל כתובת שהשתנתה, גם של תתי-הקטגוריות, בלי שרשרת. העברה שעוברת
    /// 3 רמות או לתוך עצמה 422, ו-RowVersion ישן 409 עם המצב העדכני.
    /// </summary>
    [Fact]
    public async Task Update_MovesWithRedirectsAndChecks()
    {
        var a = await CreateAsync("a");
        var b = await CreateAsync("b", a.Id);
        var c = await CreateAsync("c", b.Id);
        var d = await CreateAsync("d");
        var e = await CreateAsync("e", d.Id);

        var renamed = await UpdateAsync(b, a.Id, $"b2-{_tag}");
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        b = (await renamed.Content.ReadFromJsonAsync<AdminCategoryDto>())!;
        Assert.Equal($"/category/a-{_tag}/b2-{_tag}", await RedirectOfAsync($"/category/a-{_tag}/b-{_tag}"));
        Assert.Equal($"/category/a-{_tag}/b2-{_tag}/c-{_tag}", await RedirectOfAsync($"/category/a-{_tag}/b-{_tag}/c-{_tag}"));

        var moved = await UpdateAsync(b, d.Id);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        b = (await moved.Content.ReadFromJsonAsync<AdminCategoryDto>())!;
        Assert.Equal($"d-{_tag}/b2-{_tag}", b.Path);
        Assert.Equal($"/category/d-{_tag}/b2-{_tag}/c-{_tag}", await RedirectOfAsync($"/category/a-{_tag}/b-{_tag}/c-{_tag}"));
        Assert.Equal($"/category/d-{_tag}/b2-{_tag}/c-{_tag}", await RedirectOfAsync($"/category/a-{_tag}/b2-{_tag}/c-{_tag}"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UpdateAsync(b, e.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UpdateAsync(d, (await GetAsync(c.Id)).Id)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UpdateAsync(b, b.Id)).StatusCode);

        var stale = await UpdateAsync(a, null, $"a2-{_tag}");
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        var conflict = await UpdateAsync(a, null, $"a3-{_tag}");
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        Assert.Equal($"a2-{_tag}", problem.RootElement.GetProperty("current").GetProperty("slug").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync($"/api/admin/categories/{a.Id}",
            Request($"a4-{_tag}"))).StatusCode);
    }

    /// <summary>שמירה מנקה את ה-Cache של הקטלוג: קטגוריה חדשה מופיעה מיד בעץ של האתר, ונעלמת כשמסתירים אותה.</summary>
    [Fact]
    public async Task Save_RefreshesPublicTree()
    {
        using var site = fixture.Factory.CreateClient();
        await site.GetAsync("/api/categories/tree");
        var created = await CreateAsync("visible");

        async Task<bool> InTreeAsync() =>
            (await site.GetFromJsonAsync<List<CategoryTreeDto>>("/api/categories/tree"))!.Any(n => n.Id == created.Id);

        Assert.True(await InTreeAsync());
        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(created, null, isVisible: false)).StatusCode);
        Assert.False(await InTreeAsync());
        var adminTree = (await _admin.GetFromJsonAsync<List<AdminCategoryNodeDto>>("/api/admin/categories"))!;
        Assert.False(adminTree.Single(n => n.Id == created.Id).IsVisible);
    }

    /// <summary>
    /// מחיקה של קטגוריה עם מוצרים ותת-קטגוריה: בלי יעד 422; עם יעד המוצרים עוברים (מוצר שכבר ביעד לא משוכפל), הקטגוריה
    /// הראשית שלהם מתעדכנת, תת-הקטגוריה עוברת מתחת ליעד, ונרשמות הפניות. קטגוריה ריקה נמחקת בלי יעד.
    /// </summary>
    [Fact]
    public async Task Delete_MovesProductsAndChildren()
    {
        var doomed = await CreateAsync("doomed");
        var child = await CreateAsync("kid", doomed.Id);
        var target = await CreateAsync("target");

        int moving, alreadyThere;
        await using (var db = fixture.CreateDbContext())
        {
            var ids = await db.Products.OrderBy(p => p.Id).Select(p => p.Id).Take(2).ToListAsync();
            (moving, alreadyThere) = (ids[0], ids[1]);
            db.ProductCategories.AddRange(
                new ProductCategory { CategoryId = doomed.Id, ProductId = moving },
                new ProductCategory { CategoryId = doomed.Id, ProductId = alreadyThere },
                new ProductCategory { CategoryId = target.Id, ProductId = alreadyThere });
            await db.SaveChangesAsync();
            await db.Products.Where(p => p.Id == moving)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.PrimaryCategoryId, doomed.Id));
        }

        var rowVersion = Uri.EscapeDataString(doomed.RowVersion);
        var noTarget = await _admin.DeleteAsync($"/api/admin/categories/{doomed.Id}?rowVersion={rowVersion}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noTarget.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.DeleteAsync(
            $"/api/admin/categories/{doomed.Id}?rowVersion={rowVersion}&targetCategoryId={child.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.DeleteAsync($"/api/admin/categories/{doomed.Id}")).StatusCode);

        var deleted = await _admin.DeleteAsync(
            $"/api/admin/categories/{doomed.Id}?rowVersion={rowVersion}&targetCategoryId={target.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await using (var db = fixture.CreateDbContext())
        {
            Assert.False(await db.Categories.AnyAsync(c => c.Id == doomed.Id));
            Assert.Equal(2, await db.ProductCategories.CountAsync(pc => pc.CategoryId == target.Id));
            Assert.Equal(target.Id, await db.Products.Where(p => p.Id == moving).Select(p => p.PrimaryCategoryId).SingleAsync());
            Assert.Equal(target.Id, await db.Categories.Where(c => c.Id == child.Id).Select(c => c.ParentId).SingleAsync());
        }

        Assert.Equal($"/category/target-{_tag}", await RedirectOfAsync($"/category/doomed-{_tag}"));
        Assert.Equal($"/category/target-{_tag}/kid-{_tag}", await RedirectOfAsync($"/category/doomed-{_tag}/kid-{_tag}"));

        var empty = await CreateAsync("empty", target.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync(
            $"/api/admin/categories/{empty.Id}?rowVersion={Uri.EscapeDataString(empty.RowVersion)}")).StatusCode);
        Assert.Equal($"/category/target-{_tag}", await RedirectOfAsync($"/category/target-{_tag}/empty-{_tag}"));
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/categories/{empty.Id}")).StatusCode);
    }

    /// <summary>סדר חדש נשמר לפי הרשימה; רשימה שלא תואמת את תתי-הקטגוריות בפועל מחזירה 409 עם העץ העדכני.</summary>
    [Fact]
    public async Task Reorder_SetsOrderOrReturns409()
    {
        var parent = await CreateAsync("parent");
        var first = await CreateAsync("first", parent.Id);
        var second = await CreateAsync("second", parent.Id);

        var response = await _admin.PutAsJsonAsync("/api/admin/categories/order",
            new ReorderCategoriesRequest(parent.Id, [second.Id, first.Id]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var tree = (await response.Content.ReadFromJsonAsync<List<AdminCategoryNodeDto>>())!;
        Assert.Equal([second.Id, first.Id], tree.Single(n => n.Id == parent.Id).Children.Select(c => c.Id));

        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PutAsJsonAsync("/api/admin/categories/order",
            new ReorderCategoriesRequest(parent.Id, [first.Id]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync("/api/admin/categories/order",
            new ReorderCategoriesRequest(parent.Id, [first.Id, first.Id]))).StatusCode);
    }

    /// <summary>
    /// מקרי קצה: כתובת תפוסה בשינוי שם 422; שינוי כתובת וחזרה לא משאיר הפניה מהכתובת הפעילה; RowVersion ישן במחיקה 409;
    /// יעד שבו תת-קטגוריה תעבור 3 רמות 422; קופונים עוברים ליעד; ויצירה מחדש של כתובת שנמחקה מוחקת את ההפניה ממנה.
    /// </summary>
    [Fact]
    public async Task EdgeCases()
    {
        var a = await CreateAsync("ea");
        var b = await CreateAsync("eb");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await UpdateAsync(b, null, a.Slug)).StatusCode);

        var renamed = (await (await UpdateAsync(a, null, $"ea2-{_tag}")).Content.ReadFromJsonAsync<AdminCategoryDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await UpdateAsync(renamed, null, $"ea-{_tag}")).StatusCode);
        Assert.Null(await RedirectOfAsync($"/category/ea-{_tag}"));
        Assert.Equal($"/category/ea-{_tag}", await RedirectOfAsync($"/category/ea2-{_tag}"));

        var doomed = await CreateAsync("gone");
        var child = await CreateAsync("gone-kid", doomed.Id);
        await CreateAsync("gone-leaf", child.Id);
        var deepTarget = await CreateAsync("deep-target", b.Id);
        int couponId;
        await using (var db = fixture.CreateDbContext())
        {
            var coupon = new Coupon
            {
                Code = $"CAT{_tag}", NormalizedCode = $"CAT{_tag}".ToUpperInvariant(), Type = CouponType.Percent, Value = 10,
                CategoryId = doomed.Id,
            };
            db.Coupons.Add(coupon);
            await db.SaveChangesAsync();
            couponId = coupon.Id;
        }

        var stale = Uri.EscapeDataString(doomed.RowVersion);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.DeleteAsync(
            $"/api/admin/categories/{doomed.Id}?rowVersion={stale}&targetCategoryId={deepTarget.Id}")).StatusCode);

        // שינוי שם בלבד (בלי שינוי כתובת) מקדם את ה-RowVersion, וה-RowVersion הקודם הופך לישן.
        Assert.Equal(HttpStatusCode.OK, (await _admin.PutAsJsonAsync($"/api/admin/categories/{doomed.Id}",
            Request(doomed.Slug, null, doomed.RowVersion) with { Name = "שם חדש" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.DeleteAsync(
            $"/api/admin/categories/{doomed.Id}?rowVersion={stale}&targetCategoryId={b.Id}")).StatusCode);

        var current = Uri.EscapeDataString((await GetAsync(doomed.Id)).RowVersion);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync(
            $"/api/admin/categories/{doomed.Id}?rowVersion={current}&targetCategoryId={b.Id}")).StatusCode);
        await using (var db = fixture.CreateDbContext())
        {
            Assert.Equal(b.Id, await db.Coupons.Where(c => c.Id == couponId).Select(c => c.CategoryId).SingleAsync());
            db.Coupons.Remove(await db.Coupons.SingleAsync(c => c.Id == couponId));
            await db.SaveChangesAsync();
        }

        Assert.Equal($"/category/eb-{_tag}", await RedirectOfAsync($"/category/gone-{_tag}"));
        await CreateAsync("gone");
        Assert.Null(await RedirectOfAsync($"/category/gone-{_tag}"));
    }

    /// <summary>אורח 401 ולקוח 403.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/categories")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await customer.PostAsJsonAsync("/api/admin/categories", Request($"x-{_tag}"))).StatusCode);
    }
}
