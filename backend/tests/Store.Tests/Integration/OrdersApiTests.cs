using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Account;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Orders;
using Store.BL.Services.Orders;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>בדיקות יצירת הזמנה מהקופה (T-32, F16, R5) וביטול הזמנות שלא שולמו.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class OrdersApiTests(ApiFixture fixture) : IAsyncLifetime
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

    /// <summary>כל בדיקה בדפדפן משלה; בדיקה שמשנה מוצר מחזירה אותו.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>לקוח HTTP עם עוגיות משלו, כמו דפדפן נפרד.</summary>
    private HttpClient NewBrowser() =>
        fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    /// <summary>טופס קופה תקין.</summary>
    private static CreateOrderRequest ValidForm() => new()
    {
        FirstName = "שרה",
        LastName = "כהן",
        Phone = "050-123-4567",
        Email = "sara@example.com",
        City = "בני ברק",
        Street = "רבי עקיבא 10",
        Floor = "3",
        HasElevator = true,
        DeliveryNotes = "  ",
        AcceptTerms = true,
    };

    /// <summary>וריאציה מוצגת בייצור לפי הזמנה, של מוצר לקנייה בלי אפשרויות מחיר.</summary>
    private async Task<ProductVariant> SimpleVariantAsync(int skip = 0)
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants
            .Include(v => v.Product)
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && !v.Product.PriceOptions.Any() && v.IsAvailable && v.Stock == null)
            .OrderBy(v => v.Id)
            .Skip(skip)
            .FirstAsync();
    }

    /// <summary>דפדפן עם שני מוצרים בסל.</summary>
    private async Task<HttpClient> BrowserWithCartAsync(int skip = 0)
    {
        var browser = NewBrowser();
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = (await SimpleVariantAsync(skip)).Id, Quantity = 2 });
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = (await SimpleVariantAsync(skip + 1)).Id });
        return browser;
    }

    /// <summary>
    /// הזמנה מהסל: 201 עם נתוני התשלום, ובמסד הזמנה ממתינה לתשלום עם הסכומים של הסל, Snapshot לכל שורה,
    /// טלפון בספרות בלבד, רשומת Audit, והסל המקורי. הסל עצמו לא מתרוקן עד התשלום.
    /// </summary>
    [Fact]
    public async Task Create_LocksCartTotalsAndKeepsCart()
    {
        using var browser = await BrowserWithCartAsync();
        var cart = (await browser.GetFromJsonAsync<CartDto>("/api/cart"))!;

        var response = await browser.PostAsJsonAsync("/api/orders", ValidForm());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var checkout = (await response.Content.ReadFromJsonAsync<CheckoutDto>())!;
        Assert.Equal(cart.Total, checkout.Total);
        Assert.Equal(OrderLimits.MaxInstallments, checkout.Payment.MaxInstallments);

        await using var db = fixture.CreateDbContext();
        var order = await db.Orders.Include(o => o.Items).Include(o => o.StatusHistory)
            .SingleAsync(o => o.PublicToken == checkout.PublicToken);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);

        // העסקה נפתחה בנדרים פלוס בסכום הנעול, עם מספר ההזמנה בהערה, הטוקן ב-Param2 וכתובת ה-callback (D82).
        var request = fixture.Nedarim.RequestFor(order.PaymentTransactionId!);
        Assert.Equal(cart.Total, request.Amount);
        Assert.Equal($"הזמנה {checkout.OrderNumber}", request.Comment);
        Assert.Equal(order.PaymentNonce.ToString("N"), request.Param2);
        Assert.Equal($"{ApiFixture.NedarimCallbackBaseUrl}/api/payments/nedarim/callback?created=[ID]", request.CallbackUrl);
        Assert.Equal(("שרה", "כהן", "sara@example.com"), (request.FirstName, request.LastName, request.Mail));
        Assert.StartsWith("https://www.matara.pro/nedarimplus/iframe/v3/?language=he&", checkout.Payment.FrameUrl);
        Assert.Contains($"TransactionId={order.PaymentTransactionId}", checkout.Payment.FrameUrl);
        Assert.Contains($"Key={order.PaymentKey}", checkout.Payment.FrameUrl);
        Assert.Contains("MaxPayments=12", checkout.Payment.FrameUrl);
        Assert.Equal((cart.Subtotal, cart.DeliveryTotal, cart.Total), (order.Subtotal, order.DeliveryFee, order.Total));
        Assert.Equal("0501234567", order.Phone);
        Assert.Null(order.DeliveryNotes);
        Assert.Null(order.UserId);
        Assert.NotNull(order.CartId);
        Assert.Equal(cart.Lines.Select(l => (l.VariantId, l.Quantity, l.UnitPrice, l.LineTotal)),
            order.Items.OrderBy(i => i.Id).Select(i => (i.VariantId!.Value, i.Quantity, i.UnitPrice, i.LineTotal)));
        Assert.All(order.Items, i => Assert.Contains("choices", i.OptionsSnapshot));
        foreach (var (line, item) in cart.Lines.Zip(order.Items.OrderBy(i => i.Id)))
        {
            Assert.Equal((line.ProductName, line.Sku), (item.NameSnapshot, item.SkuSnapshot));
            Assert.Equal(line.DeliveryFee, item.UnitDeliveryFee * item.Quantity);
        }
        var history = Assert.Single(order.StatusHistory);
        Assert.Equal((null, OrderStatus.PendingPayment), (history.PreviousStatus, history.NewStatus));

        Assert.Equal(cart.Lines.Count, (await browser.GetFromJsonAsync<CartDto>("/api/cart"))!.Lines.Count);
    }

    /// <summary>לקוחה מחוברת: ההזמנה משויכת לחשבון שלה.</summary>
    [Fact]
    public async Task Create_LoggedIn_LinksUser()
    {
        using var browser = NewBrowser();
        var email = $"order-{Guid.NewGuid():N}@example.com";
        await browser.PostAsJsonAsync("/api/account/register", new RegisterRequest("שרה כהן", email, "Secret123", null, FakeTurnstileVerifier.PassToken));
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = (await SimpleVariantAsync(2)).Id });

        var response = await browser.PostAsJsonAsync("/api/orders", ValidForm());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var checkout = (await response.Content.ReadFromJsonAsync<CheckoutDto>())!;
        await using var db = fixture.CreateDbContext();
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
        Assert.Equal(userId, await db.Orders.Where(o => o.PublicToken == checkout.PublicToken).Select(o => o.UserId).SingleAsync());
    }

    /// <summary>סל ריק: 409, ולא נוצרת הזמנה.</summary>
    [Fact]
    public async Task EmptyCart_Returns409()
    {
        using var browser = NewBrowser();

        var response = await browser.PostAsJsonAsync("/api/orders", ValidForm());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    /// <summary>מוצר בסל שהוסתר: 409 עם הסל המעודכן, שבו השורה מסומנת. בסוף המוצר חוזר.</summary>
    [Fact]
    public async Task CartWithUnavailableLine_Returns409WithCart()
    {
        var variant = await SimpleVariantAsync(4);
        using var browser = NewBrowser();
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = variant.Id });
        await using var db = fixture.CreateDbContext();
        await db.Products.Where(p => p.Id == variant.ProductId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, ProductStatus.Hidden));

        try
        {
            var response = await browser.PostAsJsonAsync("/api/orders", ValidForm());

            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("ProductUnavailable", body.GetProperty("cart").GetProperty("lines")[0].GetProperty("issue").GetString());
        }
        finally
        {
            await db.Products.Where(p => p.Id == variant.ProductId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, ProductStatus.Published));
        }
    }

    /// <summary>טופס לא תקין: 400 עם השדה הבעייתי, ולא נוצרת הזמנה.</summary>
    [Theory]
    [InlineData("AcceptTerms")]
    [InlineData("Phone")]
    [InlineData("Email")]
    [InlineData("City")]
    public async Task InvalidForm_Returns400(string field)
    {
        using var browser = await BrowserWithCartAsync(5);
        var form = ValidForm();
        switch (field)
        {
            case "AcceptTerms": form.AcceptTerms = false; break;
            case "Phone": form.Phone = "123"; break;
            case "Email": form.Email = "not-an-email"; break;
            default: form.City = "   "; break;
        }

        var response = await browser.PostAsJsonAsync("/api/orders", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains($"\"{field}\"", await response.Content.ReadAsStringAsync());
    }

    /// <summary>יוצר הזמנה מהסל של הדפדפן, ומוודא שהתשובה 201.</summary>
    private static async Task<CheckoutDto> CreateOrderAsync(HttpClient browser)
    {
        var response = await browser.PostAsJsonAsync("/api/orders", ValidForm());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CheckoutDto>())!;
    }

    /// <summary>
    /// שליחה חוזרת מאותו סל (חזרה אחורה): ההזמנה הקודמת שעוד ממתינה מתבטלת עם Audit, ונשארת רק החדשה לתשלום.
    /// </summary>
    [Fact]
    public async Task SecondSubmit_CancelsPreviousPendingOrder()
    {
        using var browser = await BrowserWithCartAsync(10);

        var first = await CreateOrderAsync(browser);
        var second = await CreateOrderAsync(browser);

        await using var db = fixture.CreateDbContext();
        var previous = await db.Orders.Include(o => o.StatusHistory).SingleAsync(o => o.PublicToken == first.PublicToken);
        Assert.Equal(OrderStatus.Cancelled, previous.Status);
        Assert.Contains(previous.StatusHistory, h => h.NewStatus == OrderStatus.Cancelled && h.ChangedBy == OrderCommandService.CheckoutActor);
        Assert.Equal(OrderStatus.PendingPayment,
            await db.Orders.Where(o => o.PublicToken == second.PublicToken).Select(o => o.Status).SingleAsync());
    }

    /// <summary>לחיצה כפולה (שתי בקשות במקביל): בסוף יש בדיוק הזמנה אחת שממתינה לתשלום מהסל.</summary>
    [Fact]
    public async Task ParallelSubmits_LeaveOnePendingOrder()
    {
        using var browser = await BrowserWithCartAsync(12);

        var responses = await Task.WhenAll(
            browser.PostAsJsonAsync("/api/orders", ValidForm()),
            browser.PostAsJsonAsync("/api/orders", ValidForm()));

        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        var tokens = new List<Guid>();
        foreach (var response in responses.Where(r => r.StatusCode == HttpStatusCode.Created))
        {
            tokens.Add((await response.Content.ReadFromJsonAsync<CheckoutDto>())!.PublicToken);
        }

        await using var db = fixture.CreateDbContext();
        var cartIds = await db.Orders.Where(o => tokens.Contains(o.PublicToken)).Select(o => o.CartId).Distinct().ToListAsync();
        var cartId = Assert.Single(cartIds);
        Assert.Equal(1, await db.Orders.CountAsync(o => o.CartId == cartId && o.Status == OrderStatus.PendingPayment));
    }

    /// <summary>
    /// התחברות בעמוד הקופה, כשבחשבון כבר היו פריטים: ההזמנה לא נוצרת, חוזר 409 עם הסל המאוחד, ובשליחה הבאה
    /// ההזמנה נוצרת מהסל המלא.
    /// </summary>
    [Fact]
    public async Task LoginAtCheckoutWithSavedItems_ReturnsCartFirst()
    {
        var email = $"order-{Guid.NewGuid():N}@example.com";
        using (var setup = NewBrowser())
        {
            await setup.PostAsJsonAsync("/api/account/register", new RegisterRequest("שרה כהן", email, "Secret123", null, FakeTurnstileVerifier.PassToken));
            await setup.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = (await SimpleVariantAsync(14)).Id });
        }

        using var browser = NewBrowser();
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = (await SimpleVariantAsync(15)).Id });
        await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, "Secret123", false));

        var first = await browser.PostAsJsonAsync("/api/orders", ValidForm());

        Assert.Equal(HttpStatusCode.Conflict, first.StatusCode);
        var body = await first.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, body.GetProperty("cart").GetProperty("lines").GetArrayLength());
        var checkout = await CreateOrderAsync(browser);
        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.OrderItems.CountAsync(i => i.Order.PublicToken == checkout.PublicToken));
    }

    /// <summary>
    /// הזמנה שלא שולמה 24 שעות מתבטלת עם רשומת Audit; הזמנה שנפתח לה חלון תשלום מחכה עוד סבב התאמה (25.5 שעות), כי
    /// החלון עדיין שמיש וה-callback אולי אבד (D82); הזמנה חדשה יותר נשארת ממתינה. הרצה שנייה לא מבטלת כלום.
    /// </summary>
    [Fact]
    public async Task ExpiredPendingOrders_AreCancelled()
    {
        using var oldBrowser = await BrowserWithCartAsync(6);
        using var newBrowser = await BrowserWithCartAsync(8);
        using var windowBrowser = await BrowserWithCartAsync(10);
        using var noWindowBrowser = await BrowserWithCartAsync(12);
        var oldOrder = await CreateOrderAsync(oldBrowser);
        var newOrder = await CreateOrderAsync(newBrowser);
        var windowOrder = await CreateOrderAsync(windowBrowser);
        var noWindowOrder = await CreateOrderAsync(noWindowBrowser);
        await using var db = fixture.CreateDbContext();
        await db.Orders.Where(o => o.PublicToken == oldOrder.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-27)));
        await db.Orders.Where(o => o.PublicToken == windowOrder.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-25)));
        await db.Orders.Where(o => o.PublicToken == noWindowOrder.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-25))
                .SetProperty(o => o.PaymentTransactionId, (string?)null).SetProperty(o => o.PaymentKey, (string?)null));

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IOrderCommandService>();
        var firstRun = await service.CancelExpiredPendingAsync(CancellationToken.None);
        var secondRun = await service.CancelExpiredPendingAsync(CancellationToken.None);

        Assert.True(firstRun >= 1);
        Assert.Equal(0, secondRun);
        var cancelled = await db.Orders.Include(o => o.StatusHistory).SingleAsync(o => o.PublicToken == oldOrder.PublicToken);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.NotNull(cancelled.CancelledAt);
        Assert.Contains(cancelled.StatusHistory, h => h.NewStatus == OrderStatus.Cancelled && h.ChangedBy == OrderCommandService.ExpiryActor);
        Assert.Equal(OrderStatus.PendingPayment,
            await db.Orders.Where(o => o.PublicToken == newOrder.PublicToken).Select(o => o.Status).SingleAsync());
        Assert.Equal(OrderStatus.PendingPayment,
            await db.Orders.Where(o => o.PublicToken == windowOrder.PublicToken).Select(o => o.Status).SingleAsync());
        Assert.Equal(OrderStatus.Cancelled,
            await db.Orders.Where(o => o.PublicToken == noWindowOrder.PublicToken).Select(o => o.Status).SingleAsync());
    }
}
