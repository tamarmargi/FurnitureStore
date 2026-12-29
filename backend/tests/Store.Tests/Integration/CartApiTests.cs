using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Account;
using Store.BL.Dtos.Cart;
using Store.BL.Services.Cart;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>בדיקות הסל (T-30, R4) מול המסד: מחירים מהמסד, מלאי, בחירות, איחוד בהתחברות, ומחיקת סלי אורח ישנים.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class CartApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private const string Password = "Secret123";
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

    /// <summary>כל בדיקה עובדת בסל משלה (דפדפן חדש), ובדיקה שמשנה מוצר מחזירה אותו.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>לקוח HTTP עם עוגיות משלו, כמו דפדפן נפרד.</summary>
    private HttpClient NewBrowser() =>
        fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    /// <summary>
    /// וריאציה מוצגת שאפשר לקנות, של מוצר לקנייה בלי אפשרויות מחיר. stockAtLeast = עם מעקב מלאי וכמות כזו לפחות.
    /// </summary>
    private async Task<ProductVariant> SimpleVariantAsync(int? stockAtLeast = null, int skip = 0)
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants
            .Include(v => v.Product)
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && !v.Product.PriceOptions.Any() && v.IsAvailable
                        && (stockAtLeast == null ? v.Stock == null : v.Stock >= stockAtLeast && v.Stock <= 20))
            .OrderBy(v => v.Id)
            .Skip(skip)
            .FirstAsync();
    }

    /// <summary>מוסיף לסל ומחזיר את התשובה.</summary>
    private static Task<HttpResponseMessage> AddAsync(HttpClient browser, int variantId, int quantity = 1,
        List<int>? addons = null, List<int>? options = null) =>
        browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest
        {
            VariantId = variantId,
            Quantity = quantity,
            AddonIds = addons ?? [],
            PriceOptionIds = options ?? [],
        });

    /// <summary>הסל הנוכחי.</summary>
    private static async Task<CartDto> GetCartAsync(HttpClient browser) =>
        (await browser.GetFromJsonAsync<CartDto>("/api/cart"))!;

    /// <summary>
    /// אורחת מוסיפה מוצר: נוצרת עוגיית store.cart (HttpOnly), והמחירים מחושבים מהמסד: מחיר בפועל כפול הכמות,
    /// והובלה כפול הכמות. הוספה נוספת של אותו מוצר מגדילה את הכמות באותה שורה.
    /// </summary>
    [Fact]
    public async Task GuestAdd_PricesFromDatabaseAndCombinesSameLine()
    {
        var variant = await SimpleVariantAsync();
        using var browser = NewBrowser();

        var first = await AddAsync(browser, variant.Id, 2);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var cookie = Assert.Single(first.Headers.GetValues("Set-Cookie"), c => c.StartsWith(Http.CartCookieName + "="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);

        await AddAsync(browser, variant.Id, 1);
        var cart = await GetCartAsync(browser);

        var line = Assert.Single(cart.Lines);
        var unit = ProductVariant.EffectivePriceOf(variant.Price, variant.SalePrice);
        Assert.Equal(3, line.Quantity);
        Assert.Equal(unit * 3, line.LineTotal);
        Assert.Equal(variant.Product.DeliveryFee * 3, cart.DeliveryTotal);
        Assert.Equal(unit * 3 + variant.Product.DeliveryFee * 3, cart.Total);
        Assert.True(cart.CanCheckout);
    }

    /// <summary>
    /// מחיקת חשבון (D81): הסל של החשבון נמחק איתו. במכשיר אחר שבו העוגייה עוד תקפה (עד 5 דקות), הוספה לסל מחזירה 401
    /// ולא 500, וסל האורח של אותו מכשיר לא מתאחד לחשבון שכבר לא קיים.
    /// </summary>
    [Fact]
    public async Task DeletedAccount_OnAnotherDevice()
    {
        var variant = await SimpleVariantAsync();
        var email = $"cart-{Guid.NewGuid():N}@example.com";
        using var laptop = NewBrowser();
        using var phone = NewBrowser();
        await laptop.PostAsJsonAsync("/api/account/register", new RegisterRequest("לקוחה", email, Password, null, FakeTurnstileVerifier.PassToken));
        Assert.Equal(HttpStatusCode.OK, (await AddAsync(laptop, variant.Id)).StatusCode);
        await AddAsync(phone, variant.Id);
        await phone.PostAsJsonAsync("/api/account/login", new LoginRequest(email, Password, false));

        int userId;
        await using (var db = fixture.CreateDbContext())
        {
            userId = await db.Users.Where(u => u.NormalizedEmail == email.ToUpperInvariant()).Select(u => u.Id).SingleAsync();
            Assert.True(await db.Carts.AnyAsync(c => c.UserId == userId));
        }

        Assert.Equal(HttpStatusCode.NoContent,
            (await laptop.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(Password))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await AddAsync(phone, variant.Id)).StatusCode);
        await using (var db = fixture.CreateDbContext())
        {
            Assert.False(await db.Carts.AnyAsync(c => c.UserId == userId));
        }
    }

    /// <summary>מוצר מוסתר, טיוטה או "מחיר לפי הצעה", או וריאציה שלא קיימת: 404, ולא נוצר סל.</summary>
    [Fact]
    public async Task UnavailableProducts_Return404()
    {
        await using var db = fixture.CreateDbContext();
        var hidden = await db.ProductVariants.Where(v => v.Product.Status == ProductStatus.Hidden).Select(v => v.Id).FirstAsync();
        var quote = await db.ProductVariants
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Quote)
            .Select(v => v.Id).FirstAsync();
        using var browser = NewBrowser();

        foreach (var id in new[] { hidden, quote, int.MaxValue })
        {
            var response = await AddAsync(browser, id);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
    }

    /// <summary>
    /// מוצר עם אפשרויות מחיר: בלי בחירה = 400 על PriceOptionIds; עם בחירה, התוספת נכנסת למחיר היחידה.
    /// </summary>
    [Fact]
    public async Task PriceOptions_RequiredAndPriced()
    {
        await using var db = fixture.CreateDbContext();
        var variant = await db.ProductVariants
            .Include(v => v.Product).ThenInclude(p => p.PriceOptions)
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && v.IsAvailable && v.Stock == null && v.Product.PriceOptions.Any(o => o.PriceDelta > 0))
            .OrderBy(v => v.Id)
            .FirstAsync();
        var groups = variant.Product.PriceOptions.Where(o => o.IsAvailable).GroupBy(o => o.AttributeId).ToList();
        var chosen = groups.Select(g => g.OrderByDescending(o => o.PriceDelta).First()).ToList();
        using var browser = NewBrowser();

        var missing = await AddAsync(browser, variant.Id);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("PriceOptionIds", await missing.Content.ReadAsStringAsync());

        var ok = await AddAsync(browser, variant.Id, options: chosen.Select(o => o.OptionId).ToList());
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var line = Assert.Single((await ok.Content.ReadFromJsonAsync<CartDto>())!.Lines);
        Assert.Equal(ProductVariant.EffectivePriceOf(variant.Price, variant.SalePrice) + chosen.Sum(o => o.PriceDelta), line.UnitPrice);
    }

    /// <summary>
    /// מלאי: אפשר להוסיף עד המלאי, ומעבר לו 409 בלי לחשוף את הכמות. גם שינוי כמות מעל המלאי מחזיר 409.
    /// </summary>
    [Fact]
    public async Task Stock_LimitsQuantity()
    {
        var variant = await SimpleVariantAsync(stockAtLeast: 2);
        var stock = variant.Stock!.Value;
        using var browser = NewBrowser();

        var tooMany = await AddAsync(browser, variant.Id, stock + 1);
        Assert.Equal(HttpStatusCode.Conflict, tooMany.StatusCode);
        var problem = await tooMany.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        Assert.Equal("הכמות המבוקשת אינה זמינה במלאי.", problem.GetProperty("title").GetString());
        Assert.DoesNotContain(problem.EnumerateObject(), p => p.Name.Contains("stock", StringComparison.OrdinalIgnoreCase));

        var ok = await AddAsync(browser, variant.Id, stock);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var line = Assert.Single((await ok.Content.ReadFromJsonAsync<CartDto>())!.Lines);

        var update = await browser.PatchAsJsonAsync($"/api/cart/items/{line.Id}", new UpdateCartItemRequest { Quantity = stock + 1 });
        Assert.Equal(HttpStatusCode.Conflict, update.StatusCode);
    }

    /// <summary>שינוי כמות והסרה של שורה; שורה של סל אחר מחזירה 404 ולא משתנה.</summary>
    [Fact]
    public async Task UpdateAndRemove_OnlyOwnLines()
    {
        var variant = await SimpleVariantAsync();
        using var owner = NewBrowser();
        using var other = NewBrowser();
        await AddAsync(owner, variant.Id);
        var line = Assert.Single((await GetCartAsync(owner)).Lines);

        var foreignUpdate = await other.PatchAsJsonAsync($"/api/cart/items/{line.Id}", new UpdateCartItemRequest { Quantity = 5 });
        var foreignDelete = await other.DeleteAsync($"/api/cart/items/{line.Id}");
        Assert.Equal(HttpStatusCode.NotFound, foreignUpdate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignDelete.StatusCode);

        var updated = await owner.PatchAsJsonAsync($"/api/cart/items/{line.Id}", new UpdateCartItemRequest { Quantity = 4 });
        Assert.Equal(4, (await updated.Content.ReadFromJsonAsync<CartDto>())!.Lines[0].Quantity);

        var removed = await owner.DeleteAsync($"/api/cart/items/{line.Id}");
        Assert.Empty((await removed.Content.ReadFromJsonAsync<CartDto>())!.Lines);
    }

    /// <summary>
    /// מוצר שהוסתר אחרי שנכנס לסל: השורה מסומנת, הסכום לא כולל אותה, ואי אפשר להמשיך לתשלום. בסוף המוצר חוזר.
    /// </summary>
    [Fact]
    public async Task ProductHiddenAfterAdding_IsFlagged()
    {
        var variant = await SimpleVariantAsync(skip: 1);
        using var browser = NewBrowser();
        await AddAsync(browser, variant.Id);
        await using var db = fixture.CreateDbContext();
        await db.Products.Where(p => p.Id == variant.ProductId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, ProductStatus.Hidden));

        try
        {
            var cart = await GetCartAsync(browser);

            Assert.Equal(CartPricing.ProductUnavailable, Assert.Single(cart.Lines).Issue);
            Assert.Equal(0, cart.Total);
            Assert.False(cart.CanCheckout);
        }
        finally
        {
            await db.Products.Where(p => p.Id == variant.ProductId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, ProductStatus.Published));
        }
    }

    /// <summary>
    /// איחוד בהתחברות: סל האורח עובר לחשבון אחרי ההרשמה. אחר כך, סל אורח בדפדפן אחר עם אותו מוצר בכמות גדולה יותר
    /// מתאחד בהתחברות: נשארת הכמות הגדולה, ושאר השורות נשמרות. עוגיית האורח נמחקת.
    /// </summary>
    [Fact]
    public async Task Login_MergesGuestCartKeepingLargerQuantity()
    {
        var first = await SimpleVariantAsync();
        var second = await SimpleVariantAsync(skip: 2);
        var email = $"cart-{Guid.NewGuid():N}@example.com";

        using var laptop = NewBrowser();
        await AddAsync(laptop, first.Id, 1);
        await AddAsync(laptop, second.Id, 1);
        await laptop.PostAsJsonAsync("/api/account/register", new RegisterRequest("לקוחה", email, Password, null, FakeTurnstileVerifier.PassToken));
        var afterRegister = await GetCartAsync(laptop);
        Assert.Equal([first.Id, second.Id], afterRegister.Lines.Select(l => l.VariantId));

        using var phone = NewBrowser();
        await AddAsync(phone, first.Id, 3);
        await phone.PostAsJsonAsync("/api/account/login", new LoginRequest(email, Password, false));
        var merged = await phone.GetAsync("/api/cart");
        var cart = (await merged.Content.ReadFromJsonAsync<CartDto>())!;

        Assert.Equal(3, cart.Lines.Single(l => l.VariantId == first.Id).Quantity);
        Assert.Equal(1, cart.Lines.Single(l => l.VariantId == second.Id).Quantity);
        Assert.Contains(merged.Headers.GetValues("Set-Cookie"), c => c.StartsWith(Http.CartCookieName + "=;"));
        Assert.Equal(cart.Lines.Count, (await GetCartAsync(laptop)).Lines.Count);
    }

    /// <summary>
    /// סל אורח שלא השתנה 30 יום נמחק במשימת הניקוי. סל אורח חדש יותר, וסל ישן של משתמש מחובר, נשארים.
    /// </summary>
    [Fact]
    public async Task ExpiredGuestCarts_AreDeleted()
    {
        var variant = await SimpleVariantAsync();
        using var old = NewBrowser();
        using var recent = NewBrowser();
        using var member = NewBrowser();
        var oldToken = GuestToken(await AddAsync(old, variant.Id));
        await AddAsync(recent, variant.Id);
        var email = $"cart-{Guid.NewGuid():N}@example.com";
        await member.PostAsJsonAsync("/api/account/register", new RegisterRequest("לקוחה", email, Password, null, FakeTurnstileVerifier.PassToken));
        await AddAsync(member, variant.Id);

        await using var db = fixture.CreateDbContext();
        var memberId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        await db.Carts.Where(c => c.AnonymousToken == oldToken || c.UserId == memberId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpdatedAt, DateTime.UtcNow.AddDays(-31)));

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ICartCommandService>().DeleteExpiredGuestCartsAsync(CancellationToken.None);
        }

        Assert.False(await db.Carts.AnyAsync(c => c.AnonymousToken == oldToken));
        Assert.Empty((await GetCartAsync(old)).Lines);
        Assert.Single((await GetCartAsync(recent)).Lines);
        Assert.Single((await GetCartAsync(member)).Lines);
    }

    /// <summary>
    /// לחיצה כפולה על "הוסף לסל" אצל משתמשת מחוברת שעוד אין לה סל: שתי הבקשות מצליחות, ונוצרים סל אחד ושורה אחת
    /// בכמות 2 (בלי 500 ובלי שורה כפולה).
    /// </summary>
    [Fact]
    public async Task ParallelAdds_CreateOneCartAndOneLine()
    {
        var variant = await SimpleVariantAsync();
        using var browser = NewBrowser();
        await browser.PostAsJsonAsync("/api/account/register",
            new RegisterRequest("לקוחה", $"cart-{Guid.NewGuid():N}@example.com", Password, null, FakeTurnstileVerifier.PassToken));

        var responses = await Task.WhenAll(AddAsync(browser, variant.Id), AddAsync(browser, variant.Id));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var line = Assert.Single((await GetCartAsync(browser)).Lines);
        Assert.Equal(2, line.Quantity);
    }

    /// <summary>
    /// אחרי התחברות, כמה קריאות לסל במקביל עם עוגיית האורח: כולן מצליחות, והשורות של האורח מאוחדות פעם אחת בלבד.
    /// </summary>
    [Fact]
    public async Task ParallelRequestsAfterLogin_MergeOnce()
    {
        var first = await SimpleVariantAsync();
        var second = await SimpleVariantAsync(skip: 3);
        var email = $"cart-{Guid.NewGuid():N}@example.com";
        using (var setup = NewBrowser())
        {
            await setup.PostAsJsonAsync("/api/account/register", new RegisterRequest("לקוחה", email, Password, null, FakeTurnstileVerifier.PassToken));
            await AddAsync(setup, first.Id);
        }

        using var browser = NewBrowser();
        await AddAsync(browser, second.Id, 2);
        await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, Password, false));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => browser.GetAsync("/api/cart")));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var cart = await GetCartAsync(browser);
        Assert.Equal(2, cart.Lines.Count);
        Assert.Equal(2, cart.Lines.Single(l => l.VariantId == second.Id).Quantity);
    }

    /// <summary>הוספה שמצטברת מעל 99 יחידות באותה שורה: 400, והכמות בסל לא משתנה.</summary>
    [Fact]
    public async Task AccumulatedQuantityOver99_Returns400()
    {
        var variant = await SimpleVariantAsync();
        using var browser = NewBrowser();
        await AddAsync(browser, variant.Id, 60);

        var response = await AddAsync(browser, variant.Id, 40);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(60, Assert.Single((await GetCartAsync(browser)).Lines).Quantity);
    }

    /// <summary>הטוקן של סל האורח מתוך כותרת Set-Cookie של התשובה.</summary>
    private static Guid GuestToken(HttpResponseMessage response)
    {
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(Http.CartCookieName + "="));
        return Guid.Parse(cookie[(Http.CartCookieName.Length + 1)..cookie.IndexOf(';')]);
    }

    /// <summary>קלט לא תקין: כמות 0 או מעל 99 = 400 עם השדה Quantity.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public async Task InvalidQuantity_Returns400(int quantity)
    {
        var variant = await SimpleVariantAsync();
        using var browser = NewBrowser();

        var response = await AddAsync(browser, variant.Id, quantity);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("\"Quantity\"", await response.Content.ReadAsStringAsync());
    }

    /// <summary>רשימות תוספות ואפשרויות שנשלחו כ-null ב-JSON = 400 עם שני השדות, ולא 500.</summary>
    [Fact]
    public async Task NullSelectionLists_Return400()
    {
        var variant = await SimpleVariantAsync();
        using var browser = NewBrowser();

        var response = await browser.PostAsJsonAsync("/api/cart/items",
            new { variantId = variant.Id, quantity = 1, addonIds = (int[]?)null, priceOptionIds = (int[]?)null });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"AddonIds\"", body);
        Assert.Contains("\"PriceOptionIds\"", body);
    }

    /// <summary>שם העוגייה, כמו ב-Store.Api.Http.CartCookie.</summary>
    private static class Http
    {
        public const string CartCookieName = "store.cart";
    }
}
