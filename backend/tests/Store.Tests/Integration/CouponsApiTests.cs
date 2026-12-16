using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Coupons;
using Store.BL.Dtos.Orders;
using Store.BL.Services.Orders;
using Store.DAL.Entities;
using Store.DAL.External.Nedarim;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// קופונים (T-47, F32, D41) מול API ומסד אמיתיים: ניהול הקופונים, הזנה בסל, נעילה בהזמנה, וספירת שימוש שמוחזרת כשהזמנה
/// מתבטלת לפני תשלום. כל בדיקה יוצרת קופונים עם קוד ייחודי.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class CouponsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>קטלוג לדוגמה אם המסד ריק, דפדפן מנהלת, ותגית ייחודית לקודים.</summary>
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
        _tag = "C" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>בקשת קופון: 10% לכל החנות, פעיל.</summary>
    private SaveCouponRequest Request(string suffix, string type = "Percent", decimal value = 10) =>
        new($"{_tag}-{suffix}".ToLowerInvariant(), type, value, null, null, null, null, null, true, null);

    /// <summary>יוצר קופון דרך ה-API.</summary>
    private async Task<AdminCouponDto> CreateAsync(SaveCouponRequest request)
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/coupons", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AdminCouponDto>())!;
    }

    /// <summary>וריאציה מוצגת בייצור לפי הזמנה, בלי מבצע ובלי אפשרויות מחיר; skip בוחר אחרת.</summary>
    private async Task<ProductVariant> VariantAsync(int skip)
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants
            .Include(v => v.Product)
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && !v.Product.PriceOptions.Any() && v.IsAvailable && v.Stock == null && v.SalePrice == null)
            .OrderByDescending(v => v.Id)
            .Skip(skip)
            .FirstAsync();
    }

    /// <summary>דפדפן עם מוצר אחד בסל.</summary>
    private async Task<HttpClient> BrowserWithCartAsync(int skip)
    {
        var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var added = await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = (await VariantAsync(skip)).Id });
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        return browser;
    }

    /// <summary>הזנת קוד בסל.</summary>
    private static Task<HttpResponseMessage> ApplyAsync(HttpClient browser, string code) =>
        browser.PostAsJsonAsync("/api/cart/coupon", new ApplyCouponRequest(code));

    /// <summary>טופס קופה תקין.</summary>
    private static CreateOrderRequest Form() => new()
    {
        FirstName = "רחל", LastName = "לוי", Phone = "052-765-4321", Email = "rachel@example.com", City = "ירושלים",
        Street = "יפו 1", Floor = "1", HasElevator = false, AcceptTerms = true,
    };

    /// <summary>כמה פעמים הקופון נוצל, מהמסד.</summary>
    private async Task<int> UsedCountAsync(int couponId)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Coupons.Where(c => c.Id == couponId).Select(c => c.UsedCount).SingleAsync();
    }

    /// <summary>
    /// ניהול: הקוד נשמר באותיות גדולות, התאריכים חוזרים כימים, קוד תפוס = 422, קלט לא תקין = 400, RowVersion ישן = 409,
    /// סינון לפי מצב, ומחיקה של קופון שלא שימש = 204.
    /// </summary>
    [Fact]
    public async Task Admin_Crud()
    {
        var created = await CreateAsync(Request("A") with
        {
            ValidFrom = new DateOnly(2026, 1, 1), ValidTo = new DateOnly(2099, 12, 31), MinOrderAmount = 500, UsageLimit = 5,
        });
        Assert.Equal($"{_tag}-A", created.Code);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2099, 12, 31)), (created.ValidFrom, created.ValidTo));
        Assert.Equal("Active", created.State);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/admin/coupons", Request("A"))).StatusCode);
        foreach (var bad in new[]
        {
            Request("B") with { Code = "a b" },
            Request("B", value: 150),
            Request("B", "Gift"),
            Request("B") with { ValidFrom = new DateOnly(2026, 5, 2), ValidTo = new DateOnly(2026, 5, 1) },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/admin/coupons", bad)).StatusCode);
        }

        var update = await _admin.PutAsJsonAsync($"/api/admin/coupons/{created.Id}",
            Request("A", "FixedAmount", 200) with { IsActive = false, RowVersion = created.RowVersion });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = (await update.Content.ReadFromJsonAsync<AdminCouponDto>())!;
        Assert.Equal(("FixedAmount", 200m, "Inactive"), (updated.Type, updated.Value, updated.State));

        var stale = await _admin.PutAsJsonAsync($"/api/admin/coupons/{created.Id}", Request("A") with { RowVersion = created.RowVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var inactive = (await _admin.GetFromJsonAsync<PagedResult<AdminCouponDto>>($"/api/admin/coupons?q={_tag}&state=inactive"))!;
        Assert.Equal([created.Id], inactive.Items.Select(c => c.Id));
        Assert.Empty((await _admin.GetFromJsonAsync<PagedResult<AdminCouponDto>>($"/api/admin/coupons?q={_tag}&state=active"))!.Items);

        var deleted = await _admin.DeleteAsync($"/api/admin/coupons/{created.Id}?rowVersion={Uri.EscapeDataString(updated.RowVersion)}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/coupons/{created.Id}")).StatusCode);
    }

    /// <summary>
    /// סל: קוד לא קיים או מושבת = 422; קופון תקין מוריד מהסכום (לא מההובלה); מינימום שלא הגיעו אליו מסומן וחוסם תשלום;
    /// הסרה מחזירה את הסכום המלא.
    /// </summary>
    [Fact]
    public async Task Cart_ApplyAndRemove()
    {
        var coupon = await CreateAsync(Request("CART"));
        var disabled = await CreateAsync(Request("OFF") with { IsActive = false });
        var minimum = await CreateAsync(Request("MIN") with { MinOrderAmount = 999_999 });
        using var browser = await BrowserWithCartAsync(0);
        var before = (await browser.GetFromJsonAsync<CartDto>("/api/cart"))!;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ApplyAsync(browser, "NO-SUCH-CODE")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ApplyAsync(browser, disabled.Code)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ApplyAsync(browser, " ")).StatusCode);

        var applied = await ApplyAsync(browser, coupon.Code.ToLowerInvariant());
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        var cart = (await applied.Content.ReadFromJsonAsync<CartDto>())!;
        var expected = Math.Round(before.Subtotal * 0.1m, 2, MidpointRounding.AwayFromZero);
        Assert.Equal(expected, cart.Discount);
        Assert.Equal(before.Total - expected, cart.Total);
        Assert.Equal((coupon.Code, (string?)null), (cart.Coupon!.Code, cart.Coupon.Issue));
        Assert.True(cart.CanCheckout);

        var notMet = (await (await ApplyAsync(browser, minimum.Code)).Content.ReadFromJsonAsync<CartDto>())!;
        Assert.Equal(CouponRules.MinOrderNotMet, notMet.Coupon!.Issue);
        Assert.False(notMet.CanCheckout);
        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync("/api/orders", Form())).StatusCode);

        var removed = (await (await browser.DeleteAsync("/api/cart/coupon")).Content.ReadFromJsonAsync<CartDto>())!;
        Assert.Null(removed.Coupon);
        Assert.Equal(before.Total, removed.Total);
    }

    /// <summary>
    /// הזמנה: ההנחה והקוד ננעלים בה והשימוש נספר; הגשה חוזרת מאותו סל לא סופרת פעמיים; קופון עם מכסה 1 מסומן בסל אחר
    /// כ"נוצל" וחוסם תשלום; ביטול של הזמנה שלא שולמה (פג תוקף) מחזיר את השימוש; קופון ששימש לא נמחק (422).
    /// </summary>
    [Fact]
    public async Task Order_CountsAndReleasesUsage()
    {
        var coupon = await CreateAsync(Request("ONCE", "FixedAmount", 50) with { UsageLimit = 1 });
        using var browser = await BrowserWithCartAsync(2);
        Assert.Equal(HttpStatusCode.OK, (await ApplyAsync(browser, coupon.Code)).StatusCode);
        var cart = (await browser.GetFromJsonAsync<CartDto>("/api/cart"))!;

        var first = await browser.PostAsJsonAsync("/api/orders", Form());
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var checkout = (await first.Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(cart.Total, checkout.Total);
        Assert.Equal(1, await UsedCountAsync(coupon.Id));

        var second = await browser.PostAsJsonAsync("/api/orders", Form());
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        var secondCheckout = (await second.Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(1, await UsedCountAsync(coupon.Id));

        await using (var db = fixture.CreateDbContext())
        {
            var order = await db.Orders.SingleAsync(o => o.PublicToken == secondCheckout.PublicToken);
            Assert.Equal((50m, coupon.Code, coupon.Id), (order.Discount, order.CouponCode, order.CouponId!.Value));
            Assert.Equal(order.Subtotal - 50 + order.DeliveryFee, order.Total);
        }

        var status = (await browser.GetFromJsonAsync<OrderStatusDto>($"/api/orders/{secondCheckout.PublicToken}/status"))!;
        Assert.Equal(50, status.Discount);

        using var other = await BrowserWithCartAsync(3);
        var exhausted = (await (await ApplyAsync(other, coupon.Code)).Content.ReadFromJsonAsync<CartDto>())!;
        Assert.Equal(CouponRules.Exhausted, exhausted.Coupon!.Issue);
        Assert.False(exhausted.CanCheckout);

        var current = (await _admin.GetFromJsonAsync<AdminCouponDto>($"/api/admin/coupons/{coupon.Id}"))!;
        Assert.Equal(("Exhausted", 2), (current.State, current.OrderCount));
        var delete = await _admin.DeleteAsync($"/api/admin/coupons/{coupon.Id}?rowVersion={Uri.EscapeDataString(current.RowVersion)}");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, delete.StatusCode);

        await using (var db = fixture.CreateDbContext())
        {
            await db.Orders.Where(o => o.PublicToken == secondCheckout.PublicToken)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-25)));
        }

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderCommandService>().CancelExpiredPendingAsync(CancellationToken.None);
        }

        Assert.Equal(0, await UsedCountAsync(coupon.Id));
        var released = (await other.GetFromJsonAsync<CartDto>("/api/cart"))!;
        Assert.Null(released.Coupon!.Issue);
        Assert.True(released.CanCheckout);
    }

    /// <summary>ביטול הזמנה ממתינה בניהול מחזיר את השימוש בקופון.</summary>
    [Fact]
    public async Task AdminCancelPending_ReleasesUsage()
    {
        var coupon = await CreateAsync(Request("ADM"));
        using var browser = await BrowserWithCartAsync(4);
        await ApplyAsync(browser, coupon.Code);
        var checkout = (await (await browser.PostAsJsonAsync("/api/orders", Form())).Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(1, await UsedCountAsync(coupon.Id));

        int orderId;
        await using (var db = fixture.CreateDbContext())
        {
            orderId = await db.Orders.Where(o => o.PublicToken == checkout.PublicToken).Select(o => o.Id).SingleAsync();
        }

        using var doc = JsonDocument.Parse(await _admin.GetStringAsync($"/api/admin/orders/{orderId}"));
        var rowVersion = doc.RootElement.GetProperty("rowVersion").GetString();
        var cancel = await _admin.PatchAsJsonAsync($"/api/admin/orders/{orderId}/status",
            new Store.BL.Dtos.Orders.UpdateOrderStatusRequest("Cancelled", rowVersion!, "בקשת הלקוחה"));
        Assert.True(cancel.StatusCode == HttpStatusCode.OK, await cancel.Content.ReadAsStringAsync());
        Assert.Equal(0, await UsedCountAsync(coupon.Id));
    }

    /// <summary>שתי הזמנות במקביל משני סלים על השימוש האחרון: רק אחת נוצרת, והשימוש נספר פעם אחת.</summary>
    [Fact]
    public async Task ParallelCheckouts_OnlyOneGetsTheLastUse()
    {
        var coupon = await CreateAsync(Request("LAST", "FixedAmount", 20) with { UsageLimit = 1 });
        using var first = await BrowserWithCartAsync(5);
        using var second = await BrowserWithCartAsync(6);
        Assert.Equal(HttpStatusCode.OK, (await ApplyAsync(first, coupon.Code)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ApplyAsync(second, coupon.Code)).StatusCode);

        var responses = await Task.WhenAll(first.PostAsJsonAsync("/api/orders", Form()), second.PostAsJsonAsync("/api/orders", Form()));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await UsedCountAsync(coupon.Id));
    }

    /// <summary>ביטול ב-Bulk של הזמנה ממתינה מחזיר את השימוש פעם אחת; שליחה חוזרת של אותה בקשה לא מחזירה שוב.</summary>
    [Fact]
    public async Task BulkCancelPending_ReleasesOnce()
    {
        var coupon = await CreateAsync(Request("BULK"));
        using var browser = await BrowserWithCartAsync(7);
        await ApplyAsync(browser, coupon.Code);
        var checkout = (await (await browser.PostAsJsonAsync("/api/orders", Form())).Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(1, await UsedCountAsync(coupon.Id));

        int orderId;
        await using (var db = fixture.CreateDbContext())
        {
            orderId = await db.Orders.Where(o => o.PublicToken == checkout.PublicToken).Select(o => o.Id).SingleAsync();
        }

        using var doc = JsonDocument.Parse(await _admin.GetStringAsync($"/api/admin/orders/{orderId}"));
        var request = new BulkUpdateOrderStatusRequest("Cancelled", [new BulkOrderItem(orderId, doc.RootElement.GetProperty("rowVersion").GetString()!)],
            "לא שולמה");
        var bulk = await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", request);
        Assert.True(bulk.StatusCode == HttpStatusCode.OK, await bulk.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", request)).StatusCode);

        Assert.Equal(0, await UsedCountAsync(coupon.Id));
    }

    /// <summary>
    /// תשלום: הקופון יוצא מהסל ונשאר נספר. הזמנה שבוטלה לפני תשלום (השימוש הוחזר) ושולמה בכל זאת: השימוש נספר שוב.
    /// </summary>
    [Fact]
    public async Task Payment_ClearsCartCoupon_AndPaidAfterCancelCountsAgain()
    {
        var coupon = await CreateAsync(Request("PAID", "FixedAmount", 30));
        using var browser = await BrowserWithCartAsync(8);
        await ApplyAsync(browser, coupon.Code);
        var paid = (await (await browser.PostAsJsonAsync("/api/orders", Form())).Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(HttpStatusCode.OK, (await PayAsync(paid)).StatusCode);
        Assert.Equal(1, await UsedCountAsync(coupon.Id));
        await using (var db = fixture.CreateDbContext())
        {
            var cartId = await db.Orders.Where(o => o.PublicToken == paid.PublicToken).Select(o => o.CartId).SingleAsync();
            Assert.Null(await db.Carts.Where(c => c.Id == cartId).Select(c => c.CouponId).SingleOrDefaultAsync());
        }

        using var late = await BrowserWithCartAsync(9);
        await ApplyAsync(late, coupon.Code);
        var cancelled = (await (await late.PostAsJsonAsync("/api/orders", Form())).Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(2, await UsedCountAsync(coupon.Id));
        await using (var db = fixture.CreateDbContext())
        {
            await db.Orders.Where(o => o.PublicToken == cancelled.PublicToken)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-25)));
        }

        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IOrderCommandService>().CancelExpiredPendingAsync(CancellationToken.None);
        }

        Assert.Equal(1, await UsedCountAsync(coupon.Id));
        Assert.Equal(HttpStatusCode.OK, (await PayAsync(cancelled)).StatusCode);
        Assert.Equal(2, await UsedCountAsync(coupon.Id));
    }

    /// <summary>תשלום מאושר בנדרים פלוס המדומה, ו-callback עליו.</summary>
    private Task<HttpResponseMessage> PayAsync(CheckoutDto checkout)
    {
        var id = $"T{Guid.NewGuid():N}";
        fixture.Nedarim.Add(new NedarimTransaction(id, true, checkout.Payment.Amount, 1, "A1", checkout.Payment.Param1,
            checkout.Payment.Param2));
        return fixture.Factory.CreateClient().PostAsync("/api/payments/nedarim/callback", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["TransactionId"] = id,
                ["Param1"] = checkout.Payment.Param1,
                ["Param2"] = checkout.Payment.Param2,
                ["Amount"] = checkout.Payment.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["LastNum"] = "4580",
            }));
    }

    /// <summary>אורח 401 בניהול הקופונים.</summary>
    [Fact]
    public async Task Guest_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/coupons")).StatusCode);
    }
}
