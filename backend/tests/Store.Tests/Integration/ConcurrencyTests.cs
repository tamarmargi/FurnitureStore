using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Orders;
using Store.BL.Dtos.Products;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// התנגשויות בין פעולות שקורות באותו רגע (T-61): שני לקוחות על היחידה האחרונה, עריכת מלאי בניהול בזמן תשלום, ביטול
/// בזמן תשלום, ו-Bulk יחד עם עדכון בודד. כל בדיקה מריצה את שתי הפעולות במקביל, ובודקת שהתוצאה עקבית בכל סדר שיצא.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ConcurrencyTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };

    // Each race runs a few times, to raise the chance that both sides read before either writes.
    private const int Rounds = 3;
    private static bool _seeded;
    private static int _skip;
    private HttpClient _admin = null!;

    /// <summary>נתוני בדיקה פעם אחת למחלקה, ודפדפן מנהלת מחובר לכל בדיקה.</summary>
    public async Task InitializeAsync()
    {
        fixture.Nedarim.Available = true;
        if (!_seeded)
        {
            await using (var db = fixture.CreateDbContext())
            {
                await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
            }

            fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();
            _seeded = true;
        }

        _admin = await fixture.CreateAdminClientAsync();
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>
    /// וריאציה מוצגת של מוצר לקנייה בלי אפשרויות מחיר, שהמלאי שלה נקבע ל-stock. כל קריאה לוקחת וריאציה אחרת, כדי
    /// שהבדיקות לא ישנו מלאי זו לזו.
    /// </summary>
    private async Task<int> VariantWithStockAsync(int? stock)
    {
        await using var db = fixture.CreateDbContext();
        var id = await db.ProductVariants
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && !v.Product.PriceOptions.Any() && v.IsAvailable && v.Stock >= 3)
            .OrderBy(v => v.Id)
            .Skip(Interlocked.Increment(ref _skip))
            .Select(v => v.Id)
            .FirstAsync();
        await db.ProductVariants.Where(v => v.Id == id).ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, stock));
        return id;
    }

    /// <summary>הזמנה ממתינה לתשלום מדפדפן חדש, עם quantity יחידות מהווריאציה.</summary>
    private async Task<CheckoutDto> CreateOrderAsync(int variantId, int quantity = 1)
    {
        using var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var added = await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = variantId, Quantity = quantity });
        Assert.True(added.IsSuccessStatusCode, await added.Content.ReadAsStringAsync());
        var response = await browser.PostAsJsonAsync("/api/orders", new CreateOrderRequest
        {
            FirstName = "מרים",
            LastName = "לוי",
            Phone = "0521234567",
            Email = "miriam@example.com",
            City = "אשדוד",
            Street = "הרצל 5",
            AcceptTerms = true,
        });
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<CheckoutDto>())!;
    }

    /// <summary>ההזמנה מהמסד, עם הפריטים, ההיסטוריה והעסקאות.</summary>
    private async Task<Order> LoadOrderAsync(int orderNumber)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Orders.AsNoTracking().Include(o => o.Items).Include(o => o.StatusHistory).Include(o => o.Payments)
            .SingleAsync(o => o.OrderNumber == orderNumber);
    }

    /// <summary>המלאי הנוכחי של הווריאציה.</summary>
    private async Task<int?> StockAsync(int variantId)
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants.Where(v => v.Id == variantId).Select(v => v.Stock).SingleAsync();
    }

    /// <summary>
    /// callback של תשלום תקין שהוכן מראש (העסקה, הטוקן והגוף נקראים מהמסד לפני ההרצה), כך שהשליחה עצמה יוצאת יחד עם
    /// הפעולה המתחרה, בלי יתרון קבוע לאחת מהן.
    /// </summary>
    private async Task<Func<Task<HttpResponseMessage>>> PreparePaymentAsync(CheckoutDto checkout)
    {
        var (created, nonce) = await NedarimCallbacks.PaymentOfAsync(fixture, checkout);
        var body = NedarimCallbacks.Success(created, nonce, checkout.Total);
        var client = fixture.Factory.CreateClient();
        return () => NedarimCallbacks.SendAsync(client, body, created);
    }

    /// <summary>
    /// שני לקוחות הזמינו את היחידה האחרונה, ושני התשלומים מגיעים באותו רגע: שתי ההזמנות משולמות (הכסף כבר נגבה), המלאי
    /// יורד ל-0 ולא מתחת, בדיוק אחת מקבלת את היחידה, והשנייה מסומנת "שולם בלי מלאי" לטיפול המנהלת (D14). 3 סבבים.
    /// </summary>
    [Fact]
    public async Task LastUnit_TwoPaymentsAtOnce_OneGetsItOtherIsFlagged()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var variantId = await VariantWithStockAsync(1);
            var first = await CreateOrderAsync(variantId);
            var second = await CreateOrderAsync(variantId);
            var payFirst = await PreparePaymentAsync(first);
            var paySecond = await PreparePaymentAsync(second);

            var responses = await Task.WhenAll(payFirst(), paySecond());

            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            var orders = new[] { await LoadOrderAsync(first.OrderNumber), await LoadOrderAsync(second.OrderNumber) };
            Assert.All(orders, o => Assert.Equal(OrderStatus.Paid, o.Status));
            Assert.Equal(0, await StockAsync(variantId));
            Assert.Equal([0, 1], orders.Select(o => o.Items.Sum(i => i.StockTaken)).Order());
            Assert.Equal(PaymentAttentionReason.OutOfStock,
                Assert.Single(orders.Single(o => o.Items.Sum(i => i.StockTaken) == 0).Payments).AttentionReason);
            Assert.Equal(PaymentAttentionReason.None,
                Assert.Single(orders.Single(o => o.Items.Sum(i => i.StockTaken) == 1).Payments).AttentionReason);
        }
    }

    /// <summary>
    /// עשרה תשלומים על אותו מוצר מגיעים באותו רגע (מבצע): כולם נקלטים ב-200 ומסומנים כשולמו, ולא 503. כל תשלום מעדכן את
    /// שורת המוצר (כמות מכירות ושדות מלאי), ולכן הם מתנגשים, וה-callback מנסה שוב עם המתנה אקראית (D84).
    /// </summary>
    [Fact]
    public async Task TenPaymentsForOneProduct_AllPaid()
    {
        var variantId = await VariantWithStockAsync(null);
        var checkouts = new List<CheckoutDto>();
        for (var i = 0; i < 10; i++)
        {
            checkouts.Add(await CreateOrderAsync(variantId));
        }

        var payments = new List<Func<Task<HttpResponseMessage>>>();
        foreach (var checkout in checkouts)
        {
            payments.Add(await PreparePaymentAsync(checkout));
        }

        var responses = await Task.WhenAll(payments.Select(pay => pay()));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        foreach (var checkout in checkouts)
        {
            Assert.Equal(OrderStatus.Paid, (await LoadOrderAsync(checkout.OrderNumber)).Status);
        }
    }

    /// <summary>
    /// המנהלת שומרת מלאי חדש למוצר בדיוק כשתשלום מוריד ממנו: אף שינוי לא הולך לאיבוד. אם השמירה הקדימה, התשלום מוריד
    /// מהמלאי החדש (20 - 2); אם התשלום הקדים, השמירה נדחית ב-409 עם המצב הנוכחי, והמלאי הוא 10 - 2. 3 סבבים.
    /// </summary>
    [Fact]
    public async Task AdminStockEdit_DuringPayment_NoChangeIsLost()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var variantId = await VariantWithStockAsync(10);
            var checkout = await CreateOrderAsync(variantId, quantity: 2);
            int productId;
            await using (var db = fixture.CreateDbContext())
            {
                productId = await db.ProductVariants.Where(v => v.Id == variantId).Select(v => v.ProductId).SingleAsync();
            }

            var loaded = (await _admin.GetFromJsonAsync<AdminProductDto>($"/api/admin/products/{productId}"))!;
            var edit = Store.BL.Mapping.AdminProductMapping.ToRequest(loaded) with
            {
                RowVersion = loaded.RowVersion,
                Variants = loaded.Variants.Select(v => v.Id == variantId ? v with { Stock = 20 } : v).ToList(),
            };
            var pay = await PreparePaymentAsync(checkout);

            var results = await Task.WhenAll(_admin.PutAsJsonAsync($"/api/admin/products/{productId}", edit), pay());
            var (save, payment) = (results[0], results[1]);

            Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
            Assert.Equal(OrderStatus.Paid, (await LoadOrderAsync(checkout.OrderNumber)).Status);
            Assert.True(save.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict, await save.Content.ReadAsStringAsync());
            Assert.Equal(save.StatusCode == HttpStatusCode.OK ? 18 : 8, await StockAsync(variantId));
        }
    }

    /// <summary>
    /// המנהלת מבטלת הזמנה שעוד לא שולמה בדיוק כשהתשלום שלה מגיע: מצב אחד עקבי. או ששולמה (הביטול נדחה, והמלאי ירד), או
    /// שבוטלה (העסקה מסומנת "שולם אחרי ביטול" להחזר, והמלאי לא ירד). אין גם Paid וגם Cancelled בהיסטוריה. 3 סבבים.
    /// </summary>
    [Fact]
    public async Task AdminCancel_DuringPayment_EndsInOneConsistentState()
    {
        for (var round = 0; round < Rounds; round++)
        {
            var variantId = await VariantWithStockAsync(10);
            var checkout = await CreateOrderAsync(variantId, quantity: 2);
            var orderId = (await LoadOrderAsync(checkout.OrderNumber)).Id;
            var rowVersion = (await _admin.GetFromJsonAsync<AdminOrderDetailsDto>($"/api/admin/orders/{orderId}"))!.RowVersion;
            var pay = await PreparePaymentAsync(checkout);

            var results = await Task.WhenAll(
                _admin.PatchAsJsonAsync($"/api/admin/orders/{orderId}/status",
                    new UpdateOrderStatusRequest("Cancelled", rowVersion, "הלקוחה ביקשה לבטל")),
                pay());
            var (cancel, payment) = (results[0], results[1]);

            Assert.Equal(HttpStatusCode.OK, payment.StatusCode);
            var order = await LoadOrderAsync(checkout.OrderNumber);
            var transaction = Assert.Single(order.Payments);
            if (order.Status == OrderStatus.Paid)
            {
                Assert.NotEqual(HttpStatusCode.OK, cancel.StatusCode);
                Assert.Equal(PaymentAttentionReason.None, transaction.AttentionReason);
                Assert.DoesNotContain(order.StatusHistory, h => h.NewStatus == OrderStatus.Cancelled);
                Assert.Equal(8, await StockAsync(variantId));
            }
            else
            {
                Assert.Equal(OrderStatus.Cancelled, order.Status);
                Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
                Assert.Equal(PaymentAttentionReason.PaidAfterCancel, transaction.AttentionReason);
                Assert.DoesNotContain(order.StatusHistory, h => h.NewStatus == OrderStatus.Paid);
                Assert.Equal(10, await StockAsync(variantId));
            }
        }
    }

    /// <summary>
    /// Bulk של 100 הזמנות ל"בייצור" בזמן שמנהלת אחרת מעבירה אחת מהן ל"מוכן למשלוח" עם אותו RowVersion: בהזמנה המשותפת
    /// בדיוק אחד מהשניים מצליח (השני מקבל Conflict), כל שאר ה-99 מתעדכנות, ולכל הזמנה נרשמת שורת היסטוריה אחת בלבד.
    /// </summary>
    [Fact]
    public async Task BulkAndSingleUpdate_OnTheSameOrder_OneWinsPerOrder()
    {
        var variantId = await VariantWithStockAsync(null);
        var orderNumbers = new List<int>();
        // Orders are created in parallel batches, and paid one by one (simultaneous payments have their own test).
        foreach (var batch in Enumerable.Range(0, 10))
        {
            var checkouts = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => CreateOrderAsync(variantId)));
            foreach (var checkout in checkouts)
            {
                Assert.Equal(HttpStatusCode.OK, (await NedarimCallbacks.PayAsync(fixture, checkout)).StatusCode);
            }

            orderNumbers.AddRange(checkouts.Select(c => c.OrderNumber));
        }

        List<(int Id, string RowVersion)> items;
        await using (var db = fixture.CreateDbContext())
        {
            var ids = await db.Orders.Where(o => orderNumbers.Contains(o.OrderNumber)).OrderBy(o => o.Id).Select(o => o.Id).ToListAsync();
            items = [];
            foreach (var id in ids)
            {
                items.Add((id, (await _admin.GetFromJsonAsync<AdminOrderDetailsDto>($"/api/admin/orders/{id}"))!.RowVersion));
            }
        }

        var shared = items[50];
        using var second = await fixture.CreateAdminClientAsync();
        var responses = await Task.WhenAll(
            _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", new BulkUpdateOrderStatusRequest(
                "InProduction", items.Select(i => new BulkOrderItem(i.Id, i.RowVersion)).ToList())),
            second.PatchAsJsonAsync($"/api/admin/orders/{shared.Id}/status",
                new UpdateOrderStatusRequest("ReadyForDelivery", shared.RowVersion)));
        var (bulkResponse, single) = (responses[0], responses[1]);

        var bulk = await bulkResponse.Content.ReadFromJsonAsync<BulkUpdateResultDto>();
        Assert.NotNull(bulk);
        var sharedResult = bulk.Results.Single(r => r.Id == shared.Id).Result;
        var singleWon = single.StatusCode == HttpStatusCode.OK;
        Assert.True(singleWon || single.StatusCode == HttpStatusCode.Conflict, await single.Content.ReadAsStringAsync());
        Assert.Equal(singleWon ? BulkItemResults.Conflict : BulkItemResults.Updated, sharedResult);
        Assert.Equal((singleWon ? 99 : 100, singleWon ? 1 : 0), (bulk.Updated, bulk.Failed));
        Assert.All(bulk.Results.Where(r => r.Id != shared.Id), r => Assert.Equal(BulkItemResults.Updated, r.Result));

        await using var check = fixture.CreateDbContext();
        var ids2 = items.Select(i => i.Id).ToList();
        var history = await check.OrderStatusHistory.Where(h => ids2.Contains(h.OrderId) && h.PreviousStatus == OrderStatus.Paid)
            .GroupBy(h => h.OrderId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        Assert.Equal(100, history.Count);
        Assert.All(history, h => Assert.Equal(1, h.Count));
        var sharedStatus = await check.Orders.Where(o => o.Id == shared.Id).Select(o => o.Status).SingleAsync();
        Assert.Equal(singleWon ? OrderStatus.ReadyForDelivery : OrderStatus.InProduction, sharedStatus);
    }
}
