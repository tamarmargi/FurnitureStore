using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Admin;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.DAL.Entities;
using Store.DAL.External.Nedarim;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות ניהול ההזמנות (T-44, F29, R6, R7, R8) מול API ומסד אמיתיים: רשימה וחיפוש, מעברי סטטוס, 409 בעדכון
/// מתחרה, 422 במעבר לא מותר, היסטוריה, החזרת מלאי בביטול, תיאום הובלה, Bulk עם Partial Success, והרשאות.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminOrdersApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static bool _seeded;
    private static int _skip;
    private HttpClient _admin = null!;

    /// <summary>נתוני בדיקה פעם אחת למחלקה, ודפדפן מנהלת מחובר לכל בדיקה.</summary>
    public async Task InitializeAsync()
    {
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

    /// <summary>הזמנה שנוצרה בבדיקה: המזהה, מספר ההזמנה, הווריאציה והכמות.</summary>
    private sealed record TestOrder(int Id, int OrderNumber, int VariantId, int Quantity, string LastName, string Phone);

    /// <summary>
    /// וריאציה עם מעקב מלאי (3 עד 50) של מוצר לקנייה בלי אפשרויות מחיר. מהסוף להתחלה, כדי לא לחלוק וריאציות עם
    /// בדיקות התשלום, וכל קריאה לוקחת וריאציה אחרת.
    /// </summary>
    private async Task<ProductVariant> NextVariantAsync()
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants
            .Include(v => v.Product)
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && !v.Product.PriceOptions.Any() && v.IsAvailable && v.Stock >= 3 && v.Stock <= 50)
            .OrderByDescending(v => v.Id)
            .Skip(Interlocked.Increment(ref _skip))
            .FirstAsync();
    }

    /// <summary>
    /// הזמנה אמיתית מהקופה, עם 2 יחידות, שם משפחה וטלפון ייחודיים לחיפוש. paid = גם callback מאומת מנדרים פלוס.
    /// stockAtPayment = המלאי של הווריאציה רגע לפני התשלום (למשל 1, כדי לדמות מלאי שלא הספיק).
    /// </summary>
    private async Task<TestOrder> CreateOrderAsync(bool paid = true, int? stockAtPayment = null)
    {
        var variant = await NextVariantAsync();
        var lastName = $"בדיקה{Guid.NewGuid():N}"[..14];
        var phone = "05" + Random.Shared.Next(10_000_000, 99_999_999).ToString(CultureInfo.InvariantCulture);
        using var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = variant.Id, Quantity = 2 });
        var response = await browser.PostAsJsonAsync("/api/orders", new CreateOrderRequest
        {
            FirstName = "רחל",
            LastName = lastName,
            Phone = phone,
            Email = "rachel@example.com",
            City = "ירושלים",
            Street = "יפו 1",
            AcceptTerms = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var checkout = (await response.Content.ReadFromJsonAsync<CheckoutDto>())!;

        if (stockAtPayment is { } stock)
        {
            await using var stockDb = fixture.CreateDbContext();
            await stockDb.ProductVariants.Where(v => v.Id == variant.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, stock));
        }

        if (paid)
        {
            var transactionId = $"T{Guid.NewGuid():N}";
            fixture.Nedarim.Add(new NedarimTransaction(transactionId, true, checkout.Payment.Amount, 1, "A1",
                checkout.Payment.Param1, checkout.Payment.Param2));
            var callback = await fixture.Factory.CreateClient().PostAsync("/api/payments/nedarim/callback",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["TransactionId"] = transactionId,
                    ["Param1"] = checkout.Payment.Param1,
                    ["Param2"] = checkout.Payment.Param2,
                    ["Amount"] = checkout.Payment.Amount.ToString(CultureInfo.InvariantCulture),
                }));
            Assert.Equal(HttpStatusCode.OK, callback.StatusCode);
        }

        await using var db = fixture.CreateDbContext();
        var id = await db.Orders.Where(o => o.OrderNumber == checkout.OrderNumber).Select(o => o.Id).SingleAsync();
        return new TestOrder(id, checkout.OrderNumber, variant.Id, 2, lastName, phone);
    }

    /// <summary>פרטי ההזמנה מה-API.</summary>
    private async Task<AdminOrderDetailsDto> GetAsync(int id) =>
        (await _admin.GetFromJsonAsync<AdminOrderDetailsDto>($"/api/admin/orders/{id}"))!;

    /// <summary>עדכון סטטוס עם ה-RowVersion הנוכחי (או זה שנשלח).</summary>
    private async Task<HttpResponseMessage> MoveAsync(int id, string status, string? rowVersion = null, string? note = null,
        DateOnly? date = null, string? window = null, decimal? refund = null, decimal? fee = null)
    {
        rowVersion ??= (await GetAsync(id)).RowVersion;
        return await _admin.PatchAsJsonAsync($"/api/admin/orders/{id}/status",
            new UpdateOrderStatusRequest(status, rowVersion, note, date, window, refund, fee));
    }

    /// <summary>מעביר הזמנה בכמה שלבים, ובודק שכל שלב הצליח.</summary>
    private async Task MoveThroughAsync(int id, params string[] statuses)
    {
        foreach (var status in statuses)
        {
            var response = status == "DeliveryScheduled"
                ? await MoveAsync(id, status, date: IsraelTime.Today().AddDays(1), window: ApiFixture.DeliveryWindows[0])
                : await MoveAsync(id, status);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    /// <summary>המלאי של הווריאציה ו-SalesCount של המוצר שלה.</summary>
    private async Task<(int? Stock, int SalesCount)> StockAsync(int variantId)
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants.Where(v => v.Id == variantId)
            .Select(v => new ValueTuple<int?, int>(v.Stock, v.Product.SalesCount))
            .SingleAsync();
    }

    /// <summary>
    /// החיפוש מוצא לפי מספר הזמנה, תחילת טלפון (גם עם מקף) ותחילת שם משפחה. בלי סטטוס מוצגות רק הזמנות לטיפול:
    /// הזמנה שלא שולמה לא מופיעה, ועם status=all כן.
    /// </summary>
    [Fact]
    public async Task List_SearchesAndHidesUnpaidByDefault()
    {
        var paid = await CreateOrderAsync();
        var unpaid = await CreateOrderAsync(paid: false);

        async Task<PagedResult<AdminOrderListItemDto>> ListAsync(string query) =>
            (await _admin.GetFromJsonAsync<PagedResult<AdminOrderListItemDto>>($"/api/admin/orders?{query}"))!;

        var byNumber = await ListAsync($"q={paid.OrderNumber}");
        var byPhone = await ListAsync($"q={paid.Phone[..3]}-{paid.Phone[3..7]}");
        var byName = await ListAsync($"q={Uri.EscapeDataString(paid.LastName[..10])}");
        var unpaidDefault = await ListAsync($"q={Uri.EscapeDataString(unpaid.LastName)}");
        var unpaidAll = await ListAsync($"q={Uri.EscapeDataString(unpaid.LastName)}&status=all");

        Assert.Contains(byNumber.Items, o => o.Id == paid.Id);
        Assert.Contains(byPhone.Items, o => o.Id == paid.Id);
        var row = Assert.Single(byName.Items);
        Assert.Equal((paid.Id, "Paid", true), (row.Id, row.Status, row.IsPaid));
        Assert.Empty(unpaidDefault.Items);
        Assert.Equal("PendingPayment", Assert.Single(unpaidAll.Items).Status);
    }

    /// <summary>סטטוס לא מוכר, מיון לא מוכר, גודל עמוד מעל 100, טווח הפוך ותאריכים קיצוניים: 400 (ולא 500).</summary>
    [Theory]
    [InlineData("to=9999-12-31")]
    [InlineData("from=0001-01-01")]
    [InlineData("status=Shipped")]
    [InlineData("sort=name")]
    [InlineData("pageSize=500")]
    [InlineData("from=2026-12-10&to=2026-12-01")]
    public async Task List_InvalidQuery_Returns400(string query)
    {
        var response = await _admin.GetAsync($"/api/admin/orders?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// מעבר מותר: 200 עם RowVersion חדש, ורשומה בהיסטוריה עם מי ביצע ומתי. מעבר לא מותר (שולמה → נמסרה) או ל-Paid:
    /// 422. הזמנה שלא קיימת: 404.
    /// </summary>
    [Fact]
    public async Task UpdateStatus_FollowsTransitionTable()
    {
        var order = await CreateOrderAsync();
        var before = await GetAsync(order.Id);

        var skip = await MoveAsync(order.Id, "Delivered");
        var toPaid = await MoveAsync(order.Id, "Paid");
        var unknown = await MoveAsync(order.Id, "Shipped");
        var missing = await _admin.PatchAsJsonAsync("/api/admin/orders/999999999/status",
            new UpdateOrderStatusRequest("InProduction", before.RowVersion));
        var ok = await MoveAsync(order.Id, "InProduction", note: "הוזמן מהספק");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, skip.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, toPaid.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var after = (await ok.Content.ReadFromJsonAsync<AdminOrderDetailsDto>())!;
        Assert.Equal("InProduction", after.Status);
        Assert.NotEqual(before.RowVersion, after.RowVersion);
        Assert.Equal(["ReadyForDelivery", "Cancelled"], after.AllowedNextStatuses);

        var history = (await _admin.GetFromJsonAsync<List<OrderHistoryEntryDto>>($"/api/admin/orders/{order.Id}/history"))!;
        Assert.Equal([null, "PendingPayment", "Paid"], history.Select(h => h.PreviousStatus));
        var last = history[^1];
        Assert.Equal(("InProduction", ApiFixture.AdminEmail, "הוזמן מהספק"), (last.NewStatus, last.ChangedBy, last.Note));
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync("/api/admin/orders/999999999/history")).StatusCode);
    }

    /// <summary>
    /// שני עדכונים מתחרים עם אותו RowVersion, במקביל: אחד 200, והשני 409 עם המצב העדכני. רשומה אחת בהיסטוריה.
    /// RowVersion ישן גם אחרי זה: 409.
    /// </summary>
    [Fact]
    public async Task ConcurrentUpdates_OneWinsOtherGets409()
    {
        var order = await CreateOrderAsync();
        var rowVersion = (await GetAsync(order.Id)).RowVersion;
        using var second = await fixture.CreateAdminClientAsync();

        var responses = await Task.WhenAll(
            _admin.PatchAsJsonAsync($"/api/admin/orders/{order.Id}/status",
                new UpdateOrderStatusRequest("InProduction", rowVersion)),
            second.PatchAsJsonAsync($"/api/admin/orders/{order.Id}/status",
                new UpdateOrderStatusRequest("ReadyForDelivery", rowVersion)));
        var stale = await MoveAsync(order.Id, "Cancelled", rowVersion, note: "ביטול");

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        var current = problem.RootElement.GetProperty("current");
        Assert.NotEqual(rowVersion, current.GetProperty("rowVersion").GetString());
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, await db.OrderStatusHistory.CountAsync(h => h.OrderId == order.Id && h.PreviousStatus == OrderStatus.Paid));
    }

    /// <summary>
    /// ביטול הזמנה ששולמה מחזיר את המלאי שירד בתשלום, מוריד את SalesCount ושומר את ההחזר; בלי הערה: 400; בלי סכום
    /// החזר, או החזר ודמי ביטול מעל סכום ההזמנה: 422. ביטול הזמנה שלא שולמה לא משנה מלאי, ואין בו החזר.
    /// </summary>
    [Fact]
    public async Task Cancel_PaidOrderRestoresStock()
    {
        var paid = await CreateOrderAsync();
        var unpaid = await CreateOrderAsync(paid: false);
        await using var db = fixture.CreateDbContext();
        var paidBefore = await db.ProductVariants.AsNoTracking().Include(v => v.Product).SingleAsync(v => v.Id == paid.VariantId);
        var unpaidStockBefore = await db.ProductVariants.Where(v => v.Id == unpaid.VariantId).Select(v => v.Stock).SingleAsync();

        var total = (await GetAsync(paid.Id)).Total;
        var noNote = await MoveAsync(paid.Id, "Cancelled", refund: 0);
        var noRefund = await MoveAsync(paid.Id, "Cancelled", note: "ביטול");
        var tooMuch = await MoveAsync(paid.Id, "Cancelled", note: "ביטול", refund: total, fee: 1);
        var unpaidWithRefund = await MoveAsync(unpaid.Id, "Cancelled", note: "כפילות", refund: 10);
        var cancelled = await MoveAsync(paid.Id, "Cancelled", note: "הלקוח ביטל, הוחזר בנדרים פלוס", refund: total - 100, fee: 100);
        var cancelledUnpaid = await MoveAsync(unpaid.Id, "Cancelled", note: "כפילות");

        Assert.Equal(HttpStatusCode.BadRequest, noNote.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noRefund.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooMuch.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unpaidWithRefund.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cancelledUnpaid.StatusCode);
        var refund = (await cancelled.Content.ReadFromJsonAsync<AdminOrderDetailsDto>())!.Refund!;
        Assert.Equal((total - 100, 100m), (refund.RefundedAmount, refund.CancellationFee));
        Assert.NotNull(refund.RefundedAt);
        Assert.Null((await GetAsync(unpaid.Id)).Refund);
        var paidAfter = await db.ProductVariants.AsNoTracking().Include(v => v.Product).SingleAsync(v => v.Id == paid.VariantId);
        Assert.Equal(paidBefore.Stock + paid.Quantity, paidAfter.Stock);
        Assert.Equal(paidBefore.Product.SalesCount - paid.Quantity, paidAfter.Product.SalesCount);
        Assert.Equal(unpaidStockBefore, await db.ProductVariants.Where(v => v.Id == unpaid.VariantId).Select(v => v.Stock).SingleAsync());
        Assert.NotNull((await GetAsync(paid.Id)).CancelledAt);
        Assert.Empty((await GetAsync(paid.Id)).AllowedNextStatuses);

        var later = await _admin.PatchAsJsonAsync($"/api/admin/orders/{paid.Id}",
            new UpdateOrderDetailsRequest((await GetAsync(paid.Id)).RowVersion, RefundedAmount: total));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, later.StatusCode);
        var corrected = await _admin.PatchAsJsonAsync($"/api/admin/orders/{paid.Id}",
            new UpdateOrderDetailsRequest((await GetAsync(paid.Id)).RowVersion, RefundedAmount: total - 50, CancellationFee: 50));
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode);
        Assert.Equal(total - 50, (await GetAsync(paid.Id)).Refund!.RefundedAmount);
    }

    /// <summary>
    /// מלאי שלא הספיק בתשלום (1 מתוך 2): ירדה יחידה אחת, ובביטול חוזרת בדיוק יחידה אחת, לא 2.
    /// </summary>
    [Fact]
    public async Task Cancel_RestoresOnlyWhatPaymentTook()
    {
        var order = await CreateOrderAsync(stockAtPayment: 1);
        Assert.Equal(0, (await StockAsync(order.VariantId)).Stock);

        var cancelled = await MoveAsync(order.Id, "Cancelled", note: "אזל במלאי", refund: (await GetAsync(order.Id)).Total);

        Assert.Equal(HttpStatusCode.OK, cancelled.StatusCode);
        Assert.Equal(1, (await StockAsync(order.VariantId)).Stock);
    }

    /// <summary>החזרה אחרי מסירה מחזירה את המלאי ומורידה את SalesCount, כמו ביטול.</summary>
    [Fact]
    public async Task Return_AfterDeliveryRestoresStock()
    {
        var order = await CreateOrderAsync();
        await MoveThroughAsync(order.Id, "ReadyForDelivery", "DeliveryScheduled", "Delivered");
        var before = await StockAsync(order.VariantId);

        var returned = await MoveAsync(order.Id, "Returned", note: "הוחזר במלואו", refund: (await GetAsync(order.Id)).Total);

        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);
        var after = await StockAsync(order.VariantId);
        Assert.Equal((before.Stock + order.Quantity, before.SalesCount - order.Quantity), (after.Stock, after.SalesCount));
    }

    /// <summary>
    /// תיאום הובלה מחייב תאריך וחלון שעות מהרשימה (400 בלעדיהם או עם חלון אחר); דחייה דרך עדכון הפרטים נרשמת
    /// בהיסטוריה; חזרה ל"מוכנה להובלה" מוחקת את המועד. ההערות הפנימיות נשמרות.
    /// </summary>
    [Fact]
    public async Task DeliveryScheduling_RequiresDateAndWindow()
    {
        var order = await CreateOrderAsync();
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(order.Id, "ReadyForDelivery")).StatusCode);
        var date = IsraelTime.Today().AddDays(3);

        var noWindow = await MoveAsync(order.Id, "DeliveryScheduled", date: date);
        var otherWindow = await MoveAsync(order.Id, "DeliveryScheduled", date: date, window: "20:00-22:00");
        var past = await MoveAsync(order.Id, "DeliveryScheduled", date: IsraelTime.Today().AddDays(-1), window: ApiFixture.DeliveryWindows[0]);
        var scheduled = await MoveAsync(order.Id, "DeliveryScheduled", date: date, window: ApiFixture.DeliveryWindows[0]);

        Assert.Equal(HttpStatusCode.BadRequest, noWindow.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, otherWindow.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);
        Assert.Equal(HttpStatusCode.OK, scheduled.StatusCode);

        var rowVersion = (await GetAsync(order.Id)).RowVersion;
        var moved = await _admin.PatchAsJsonAsync($"/api/admin/orders/{order.Id}",
            new UpdateOrderDetailsRequest(rowVersion, "  להתקשר לפני  ", date.AddDays(1), ApiFixture.DeliveryWindows[1]));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var details = (await moved.Content.ReadFromJsonAsync<AdminOrderDetailsDto>())!;
        Assert.Equal((date.AddDays(1), ApiFixture.DeliveryWindows[1], "להתקשר לפני"),
            (details.DeliveryDate, details.DeliveryWindow, details.InternalNotes));

        var dateOnly = await _admin.PatchAsJsonAsync($"/api/admin/orders/{order.Id}",
            new UpdateOrderDetailsRequest(details.RowVersion, DeliveryDate: date.AddDays(2), DeliveryWindow: ApiFixture.DeliveryWindows[0]));
        Assert.Equal("להתקשר לפני", (await dateOnly.Content.ReadFromJsonAsync<AdminOrderDetailsDto>())!.InternalNotes);
        var cancelScheduled = await MoveAsync(order.Id, "Cancelled", note: "ביטול", refund: 0);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cancelScheduled.StatusCode);

        var back = await MoveAsync(order.Id, "ReadyForDelivery");
        var afterBack = (await back.Content.ReadFromJsonAsync<AdminOrderDetailsDto>())!;
        Assert.Equal((null, null), (afterBack.DeliveryDate, afterBack.DeliveryWindow));
        var reschedule = await _admin.PatchAsJsonAsync($"/api/admin/orders/{order.Id}",
            new UpdateOrderDetailsRequest(afterBack.RowVersion, null, date, ApiFixture.DeliveryWindows[0]));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, reschedule.StatusCode);

        var history = (await _admin.GetFromJsonAsync<List<OrderHistoryEntryDto>>($"/api/admin/orders/{order.Id}/history"))!;
        Assert.Contains(history, h => h.PreviousStatus == "DeliveryScheduled" && h.NewStatus == "DeliveryScheduled"
                                      && h.Note!.Contains(ApiFixture.DeliveryWindows[1]));
    }

    /// <summary>
    /// Bulk עם הזמנה תקינה, הזמנה שלא קיימת, RowVersion ישן ומעבר לא מותר: כל אחת מקבלת את התוצאה שלה, והתקינה
    /// מתעדכנת (Partial Success, R8).
    /// </summary>
    [Fact]
    public async Task Bulk_ReturnsResultPerOrder()
    {
        var good = await CreateOrderAsync();
        var stale = await CreateOrderAsync();
        var unpaid = await CreateOrderAsync(paid: false);
        var staleRowVersion = (await GetAsync(stale.Id)).RowVersion;
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(stale.Id, "ReadyForDelivery")).StatusCode);

        var response = await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", new BulkUpdateOrderStatusRequest(
            "InProduction",
            [
                new BulkOrderItem(good.Id, (await GetAsync(good.Id)).RowVersion),
                new BulkOrderItem(999999999, staleRowVersion),
                new BulkOrderItem(stale.Id, staleRowVersion),
                new BulkOrderItem(unpaid.Id, (await GetAsync(unpaid.Id)).RowVersion),
            ]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = (await response.Content.ReadFromJsonAsync<BulkUpdateResultDto>())!;
        Assert.Equal((1, 3), (result.Updated, result.Failed));
        Assert.Equal(
            [BulkItemResults.Updated, BulkItemResults.NotFound, BulkItemResults.Conflict, BulkItemResults.InvalidTransition],
            result.Results.Select(r => r.Result));
        Assert.Equal((await GetAsync(good.Id)).RowVersion, result.Results[0].RowVersion);
        Assert.Equal("ReadyForDelivery", result.Results[2].CurrentStatus);
        Assert.Equal("PendingPayment", result.Results[3].CurrentStatus);
        Assert.Equal("InProduction", (await GetAsync(good.Id)).Status);
    }

    /// <summary>ביטול ב-Bulk: הזמנה שלא שולמה מתבטלת, והזמנה ששולמה לא (סכום ההחזר נרשם בכל הזמנה בנפרד).</summary>
    [Fact]
    public async Task Bulk_CancelPaidOrderNeedsRefundPerOrder()
    {
        var paid = await CreateOrderAsync();
        var unpaid = await CreateOrderAsync(paid: false);

        var response = await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", new BulkUpdateOrderStatusRequest(
            "Cancelled",
            [
                new BulkOrderItem(paid.Id, (await GetAsync(paid.Id)).RowVersion),
                new BulkOrderItem(unpaid.Id, (await GetAsync(unpaid.Id)).RowVersion),
            ],
            "ניקוי"));

        var result = (await response.Content.ReadFromJsonAsync<BulkUpdateResultDto>())!;
        Assert.Equal([BulkItemResults.InvalidTransition, BulkItemResults.Updated], result.Results.Select(r => r.Result));
        Assert.Equal("Paid", (await GetAsync(paid.Id)).Status);
    }

    /// <summary>יותר מ-100 הזמנות, תיאום הובלה ב-Bulk, או אותה הזמנה פעמיים: 400, ואף הזמנה לא מתעדכנת.</summary>
    [Fact]
    public async Task Bulk_InvalidRequest_Returns400()
    {
        var order = await CreateOrderAsync();
        var rowVersion = (await GetAsync(order.Id)).RowVersion;
        var tooMany = Enumerable.Range(1, 101).Select(i => new BulkOrderItem(i, rowVersion)).ToList();

        var responses = new[]
        {
            await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", new BulkUpdateOrderStatusRequest("InProduction", tooMany)),
            await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk",
                new BulkUpdateOrderStatusRequest("DeliveryScheduled", [new BulkOrderItem(order.Id, rowVersion)])),
            await _admin.PostAsJsonAsync("/api/admin/orders/status-bulk", new BulkUpdateOrderStatusRequest("InProduction",
                [new BulkOrderItem(order.Id, rowVersion), new BulkOrderItem(order.Id, rowVersion)])),
        };

        var nullItem = await _admin.PostAsync("/api/admin/orders/status-bulk", new StringContent(
            """{"newStatus":"InProduction","items":[null]}""", System.Text.Encoding.UTF8, "application/json"));

        Assert.All(responses.Append(nullItem), r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Equal("Paid", (await GetAsync(order.Id)).Status);
    }

    /// <summary>לוח הבקרה מה-API.</summary>
    private async Task<DashboardStatsDto> DashboardAsync() =>
        (await _admin.GetFromJsonAsync<DashboardStatsDto>("/api/admin/dashboard"))!;

    /// <summary>
    /// לוח הבקרה (T-40) מתעדכן מיד אחרי תשלום ושינוי סטטוס, בלי לחכות לפקיעת ה-Cache: תשלום מוסיף הזמנה היום, מחזור
    /// וממתינה לתיאום; תיאום להיום מוסיף הובלה היום; ביטול עם החזר מוריד את ההחזר מהמחזור, ותיקון ההחזר נרשם ביומן
    /// כהפרש. פנייה חדשה נספרת וספאם לא; עסקה לטיפול ומוצר שאזל נספרים. הבדיקות באוסף רצות אחת אחרי השנייה, ולכן
    /// משווים הפרשים ולא מספרים מוחלטים (נקודת הבסיס מחושבת מחדש, לא מה-Cache של בדיקה קודמת).
    /// </summary>
    [Fact]
    public async Task Dashboard_ReflectsChanges()
    {
        var dashboardCache = fixture.Factory.Services.GetRequiredService<IDashboardCache>();
        dashboardCache.Invalidate();
        var before = await DashboardAsync();

        var order = await CreateOrderAsync();
        var total = (await GetAsync(order.Id)).Total;
        var afterPayment = await DashboardAsync();
        await MoveThroughAsync(order.Id, "ReadyForDelivery");
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(order.Id, "DeliveryScheduled", date: IsraelTime.Today(),
            window: ApiFixture.DeliveryWindows[0])).StatusCode);
        var afterScheduling = await DashboardAsync();
        await MoveThroughAsync(order.Id, "ReadyForDelivery");
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(order.Id, "Cancelled", note: "ביטול", refund: total - 100, fee: 100)).StatusCode);
        var afterCancel = await DashboardAsync();
        var correction = await _admin.PatchAsJsonAsync($"/api/admin/orders/{order.Id}",
            new UpdateOrderDetailsRequest((await GetAsync(order.Id)).RowVersion, RefundedAmount: total - 50, CancellationFee: 50));
        Assert.Equal(HttpStatusCode.OK, correction.StatusCode);
        var afterCorrection = await DashboardAsync();

        await using var db = fixture.CreateDbContext();
        db.Leads.AddRange(
            new Lead { Type = LeadType.Contact, Name = "לקוח", Phone = "0501111111", ConsentAt = DateTime.UtcNow },
            new Lead { Type = LeadType.Contact, Name = "ספאם", Phone = "0502222222", ConsentAt = DateTime.UtcNow, IsSpam = true });
        db.PaymentTransactions.AddRange(
            new PaymentTransaction { ProviderTransactionId = $"T{Guid.NewGuid():N}", AttentionReason = PaymentAttentionReason.NoMatchingOrder, ReceivedAt = DateTime.UtcNow },
            new PaymentTransaction { ProviderTransactionId = $"T{Guid.NewGuid():N}", AttentionReason = PaymentAttentionReason.NoMatchingOrder, ReceivedAt = DateTime.UtcNow, ResolvedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var inStock = await db.Products.Where(p => p.Status == ProductStatus.Published && p.SaleType == SaleType.Purchase && p.IsInStock)
            .OrderBy(p => p.Id).Select(p => p.Id).FirstAsync();
        await db.Products.Where(p => p.Id == inStock).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsInStock, false));
        dashboardCache.Invalidate();
        DashboardStatsDto afterDirectWrites;
        try
        {
            afterDirectWrites = await DashboardAsync();
        }
        finally
        {
            await db.Products.Where(p => p.Id == inStock).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsInStock, true));
            dashboardCache.Invalidate();
        }

        Assert.Equal((before.PaidToday + 1, before.MonthRevenue + total, before.AwaitingScheduling + 1),
            (afterPayment.PaidToday, afterPayment.MonthRevenue, afterPayment.AwaitingScheduling));
        Assert.Equal((before.AwaitingScheduling, before.DeliveriesToday + 1),
            (afterScheduling.AwaitingScheduling, afterScheduling.DeliveriesToday));
        Assert.Equal((before.MonthRevenue + 100, before.AwaitingScheduling, before.DeliveriesToday),
            (afterCancel.MonthRevenue, afterCancel.AwaitingScheduling, afterCancel.DeliveriesToday));
        Assert.Equal(before.MonthRevenue + 50, afterCorrection.MonthRevenue);
        Assert.Equal([total - 100, 50m], await db.OrderRefunds.Where(r => r.OrderId == order.Id)
            .OrderBy(r => r.Id).Select(r => r.Amount).ToListAsync());
        Assert.Equal((before.NewLeads + 1, before.PaymentsNeedingAttention + 1, before.OutOfStockProducts + 1),
            (afterDirectWrites.NewLeads, afterDirectWrites.PaymentsNeedingAttention, afterDirectWrites.OutOfStockProducts));
    }

    /// <summary>לקוח מחובר מקבל 403 ואורח 401, גם ברשימה וגם בעדכון.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsJsonAsync("/api/admin/orders/status-bulk",
            new BulkUpdateOrderStatusRequest("InProduction", [new BulkOrderItem(1, "AAAAAAAAAAA=")]))).StatusCode);
    }
}
