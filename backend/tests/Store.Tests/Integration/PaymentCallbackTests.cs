using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Orders;
using Store.BL.Services.Email;
using Store.BL.Services.Payments;
using Store.DAL.Entities;
using Store.DAL.External.Nedarim;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// התשלום בנדרים פלוס (T-33/T-34/T-35, R5, D14, D82) מול המסד ונדרים פלוס מדומה: callback חתום, כפילות, ניסיון שנכשל,
/// חתימה שגויה, סכום וטוקן שגויים, תשלום אחרי ביטול, מלאי שאזל, פתיחת חלון התשלום מחדש, וההתאמה מול ההיסטוריה.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class PaymentCallbackTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static bool _seeded;
    private static int _skip;

    /// <summary>נתוני בדיקה ו-Cache נקי, פעם אחת לפני הבדיקה הראשונה במחלקה.</summary>
    public async Task InitializeAsync()
    {
        fixture.Nedarim.Available = true;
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

    /// <summary>נדרים פלוס חוזרת להיות זמינה גם אם בדיקה כיבתה אותה.</summary>
    public Task DisposeAsync()
    {
        fixture.Nedarim.Available = true;
        return Task.CompletedTask;
    }

    /// <summary>הזמנה שנוצרה מהסל, עם הדפדפן, הווריאציה והכמות שלה.</summary>
    private sealed record PendingOrder(HttpClient Browser, CheckoutDto Checkout, int VariantId, int Quantity);

    /// <summary>
    /// וריאציה מוצגת עם מעקב מלאי (לפחות 3) של מוצר לקנייה בלי אפשרויות מחיר. כל קריאה לוקחת וריאציה אחרת,
    /// כדי שהבדיקות לא ישנו מלאי זו לזו.
    /// </summary>
    private async Task<ProductVariant> NextVariantAsync()
    {
        await using var db = fixture.CreateDbContext();
        return await db.ProductVariants
            .Include(v => v.Product)
            .Where(v => v.Product.Status == ProductStatus.Published && v.Product.SaleType == SaleType.Purchase
                        && !v.Product.PriceOptions.Any() && v.IsAvailable && v.Stock >= 3 && v.Stock <= 50)
            .OrderBy(v => v.Id)
            .Skip(Interlocked.Increment(ref _skip))
            .FirstAsync();
    }

    /// <summary>טופס קופה תקין.</summary>
    private static CreateOrderRequest Form() => new()
    {
        FirstName = "שרה",
        LastName = "כהן",
        Phone = "0501234567",
        Email = "sara@example.com",
        City = "בני ברק",
        Street = "רבי עקיבא 10",
        AcceptTerms = true,
    };

    /// <summary>דפדפן חדש עם 2 יחידות בסל, והזמנה ממתינה לתשלום ממנו.</summary>
    private async Task<PendingOrder> CreateOrderAsync()
    {
        var variant = await NextVariantAsync();
        var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = variant.Id, Quantity = 2 });
        var response = await browser.PostAsJsonAsync("/api/orders", Form());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return new PendingOrder(browser, (await response.Content.ReadFromJsonAsync<CheckoutDto>())!, variant.Id, 2);
    }

    /// <summary>callback חתום על ההזמנה, עם גוף שהבדיקה בונה (ברירת מחדל: תשלום תקין).</summary>
    private async Task<HttpResponseMessage> CallbackAsync(CheckoutDto checkout, Func<string, string, object>? body = null)
    {
        var (created, nonce) = await NedarimCallbacks.PaymentOfAsync(fixture, checkout);
        return await NedarimCallbacks.SendAsync(fixture.Factory.CreateClient(),
            body?.Invoke(created, nonce) ?? NedarimCallbacks.Success(created, nonce, checkout.Total), created);
    }

    /// <summary>ההזמנה מהמסד, עם ההיסטוריה והעסקאות.</summary>
    private async Task<Order> LoadOrderAsync(CheckoutDto checkout)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Orders.AsNoTracking().Include(o => o.StatusHistory).Include(o => o.Payments)
            .SingleAsync(o => o.PublicToken == checkout.PublicToken);
    }

    /// <summary>
    /// תשלום תקין: ההזמנה Paid עם Audit ומספר התשלומים, המלאי יורד ו-SalesCount עולה, הפריטים שהוזמנו יוצאים מהסל
    /// (פריט שנוסף אחרי ההזמנה נשאר), ושני מיילים בתור. ספרות הכרטיס לא נשמרות; התשובה מחזירה WEBDocID = מספר ההזמנה.
    /// </summary>
    [Fact]
    public async Task ValidCallback_MarksPaidAndUpdatesEverything()
    {
        var pending = await CreateOrderAsync();
        var extra = await NextVariantAsync();
        await pending.Browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = extra.Id });
        await using var db = fixture.CreateDbContext();
        var before = await db.ProductVariants.AsNoTracking().Include(v => v.Product).SingleAsync(v => v.Id == pending.VariantId);

        var response = await CallbackAsync(pending.Checkout, (created, nonce) =>
            NedarimCallbacks.Success(created, nonce, pending.Checkout.Total, installments: 3));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var answer = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            Assert.Equal(pending.Checkout.OrderNumber, answer.RootElement.GetProperty("WEBDocID").GetInt32());
        }

        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.NotNull(order.PaidAt);
        Assert.Equal(3, order.Installments);
        Assert.Contains(order.StatusHistory, h => h.NewStatus == OrderStatus.Paid && h.ChangedBy == PaymentCallbackService.CallbackActor);
        var payment = Assert.Single(order.Payments);
        Assert.Equal((PaymentTransactionStatus.Approved, PaymentAttentionReason.None, PaymentSource.Callback),
            (payment.Status, payment.AttentionReason, payment.Source));
        Assert.Equal("0123456", payment.ApprovalNumber);
        Assert.DoesNotContain("4580", payment.RawPayload);

        var after = await db.ProductVariants.AsNoTracking().Include(v => v.Product).SingleAsync(v => v.Id == pending.VariantId);
        Assert.Equal(before.Stock - pending.Quantity, after.Stock);
        Assert.Equal(before.Product.SalesCount + pending.Quantity, after.Product.SalesCount);

        var cart = (await pending.Browser.GetFromJsonAsync<CartDto>("/api/cart"))!;
        Assert.Equal([extra.Id], cart.Lines.Select(l => l.VariantId));

        var number = $"\"orderNumber\":\"{pending.Checkout.OrderNumber}\"";
        var emails = await db.EmailOutbox.AsNoTracking().Where(m => m.PayloadJson.Contains(number)).ToListAsync();
        Assert.Contains(emails, m => m.Template == EmailTemplateNames.OrderConfirmation && m.To == "sara@example.com");
        Assert.Contains(emails, m => m.Template == EmailTemplateNames.StoreNewOrder && m.To == ApiFixture.StoreNotificationEmail);
    }

    /// <summary>
    /// callback כפול, כולל שניים במקביל: עסקה אחת, מעבר סטטוס אחד, מלאי שיורד פעם אחת, ומייל אחד לכל נמען.
    /// </summary>
    [Fact]
    public async Task DuplicateCallbacks_ProcessOnce()
    {
        var pending = await CreateOrderAsync();
        var historyId = NedarimCallbacks.NewHistoryId();
        await using var db = fixture.CreateDbContext();
        var stockBefore = await db.ProductVariants.Where(v => v.Id == pending.VariantId).Select(v => v.Stock).SingleAsync();
        object Body(string created, string nonce) => NedarimCallbacks.Success(created, nonce, pending.Checkout.Total, historyId);

        var responses = await Task.WhenAll(CallbackAsync(pending.Checkout, Body), CallbackAsync(pending.Checkout, Body));
        var third = await CallbackAsync(pending.Checkout, Body);

        Assert.All(responses.Append(third), r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Single(order.Payments);
        Assert.Single(order.StatusHistory, h => h.NewStatus == OrderStatus.Paid);
        Assert.Equal(stockBefore - pending.Quantity,
            await db.ProductVariants.Where(v => v.Id == pending.VariantId).Select(v => v.Stock).SingleAsync());
        var number = $"\"orderNumber\":\"{pending.Checkout.OrderNumber}\"";
        Assert.Equal(2, await db.EmailOutbox.CountAsync(m => m.PayloadJson.Contains(number)));
    }

    /// <summary>
    /// ניסיון שנכשל (כרטיס שסורב, או שלב ביניים כמו בקשת קאפצ'ה) מגיע גם הוא ל-callback: 200, לא נרשם כלום, וההזמנה
    /// ממתינה; ניסיון מוצלח אחריו מסמן אותה כשולמה.
    /// </summary>
    [Fact]
    public async Task FailedAttempt_IsNotRecorded()
    {
        var pending = await CreateOrderAsync();

        var failed = await CallbackAsync(pending.Checkout, (created, nonce) => new Dictionary<string, string>
        {
            ["Status"] = "Error",
            ["Message"] = "כרטיס האשראי סורב",
            ["ErrorCode"] = "005",
            ["CreatedTransactionId"] = created,
            ["Param2"] = nonce,
            ["Amount"] = pending.Checkout.Total.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });

        Assert.Equal(HttpStatusCode.OK, failed.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Empty(order.Payments);

        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(pending.Checkout)).StatusCode);
        Assert.Equal(OrderStatus.Paid, (await LoadOrderAsync(pending.Checkout)).Status);
    }

    /// <summary>
    /// מקור שלא אומת: חתימה במפתח אחר, בלי חתימה, וחותמת זמן ישנה (שליחה חוזרת) — 401, ושום דבר לא נשמר.
    /// </summary>
    [Theory]
    [InlineData("wrong-secret")]
    [InlineData("unsigned")]
    [InlineData("stale")]
    public async Task UnverifiedSource_IsRejected(string scenario)
    {
        var pending = await CreateOrderAsync();
        var (created, nonce) = await NedarimCallbacks.PaymentOfAsync(fixture, pending.Checkout);
        var body = NedarimCallbacks.Success(created, nonce, pending.Checkout.Total);

        var response = scenario switch
        {
            "wrong-secret" => await NedarimCallbacks.SendAsync(fixture.Factory.CreateClient(), body, created,
                secret: "whsec_" + new string('f', 64)),
            "unsigned" => await NedarimCallbacks.SendAsync(fixture.Factory.CreateClient(), body, created, secret: null),
            _ => await NedarimCallbacks.SendAsync(fixture.Factory.CreateClient(), body, created,
                timestamp: DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds()),
        };

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        Assert.Empty(order.Payments);
    }

    /// <summary>
    /// מקרים שבהם ההזמנה לא מסומנת כשולמה, אבל העסקה נשמרת עם סיבה לטיפול המנהלת: סכום שונה או חסר, וטוקן שגוי או חסר
    /// (החתימה מוכיחה רק שהעדכון יצא מנדרים פלוס, ולכן ההצלבה מול ההזמנה חובה).
    /// </summary>
    [Theory]
    [InlineData("amount", PaymentTransactionStatus.AmountMismatch, PaymentAttentionReason.AmountMismatch)]
    [InlineData("no-amount", PaymentTransactionStatus.AmountMismatch, PaymentAttentionReason.AmountMismatch)]
    [InlineData("nonce", PaymentTransactionStatus.Approved, PaymentAttentionReason.NonceMismatch)]
    [InlineData("no-nonce", PaymentTransactionStatus.Approved, PaymentAttentionReason.NonceMismatch)]
    public async Task NotPaid_RecordsTransaction(string scenario, PaymentTransactionStatus status, PaymentAttentionReason reason)
    {
        var pending = await CreateOrderAsync();

        var response = await CallbackAsync(pending.Checkout, (created, nonce) =>
        {
            var body = (Dictionary<string, string>)(scenario switch
            {
                "amount" => NedarimCallbacks.Success(created, nonce, pending.Checkout.Total - 1),
                "nonce" => NedarimCallbacks.Success(created, Guid.NewGuid().ToString("N"), pending.Checkout.Total),
                _ => NedarimCallbacks.Success(created, nonce, pending.Checkout.Total),
            });
            body.Remove(scenario == "no-amount" ? "Amount" : scenario == "no-nonce" ? "Param2" : "_");
            return body;
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        var payment = Assert.Single(order.Payments);
        Assert.Equal((status, reason), (payment.Status, payment.AttentionReason));
    }

    /// <summary>
    /// עסקה שנרשמה קודם כלא תואמת (טוקן שגוי) עם אותו מזהה: ה-callback התואם שמגיע אחריה עדיין מסמן את ההזמנה כשולמה,
    /// בלי עסקה כפולה — גם אחרי שהמנהלת סגרה את ההתראה, והסגירה הקודמת נמחקת.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnmatchedFirst_DoesNotBlockMatchingOne(bool resolvedByAdmin)
    {
        var pending = await CreateOrderAsync();
        var historyId = NedarimCallbacks.NewHistoryId();
        await CallbackAsync(pending.Checkout, (created, _) =>
            NedarimCallbacks.Success(created, Guid.NewGuid().ToString("N"), pending.Checkout.Total, historyId));
        Assert.Equal(PaymentAttentionReason.NonceMismatch, Assert.Single((await LoadOrderAsync(pending.Checkout)).Payments).AttentionReason);
        if (resolvedByAdmin)
        {
            await using var db = fixture.CreateDbContext();
            var first = await db.PaymentTransactions.SingleAsync(p => p.ProviderTransactionId == historyId);
            first.ResolvedAt = DateTime.UtcNow;
            first.ResolvedBy = "admin@example.com";
            first.ResolutionNote = "נבדק";
            await db.SaveChangesAsync();
        }

        var response = await CallbackAsync(pending.Checkout, (created, nonce) =>
            NedarimCallbacks.Success(created, nonce, pending.Checkout.Total, historyId));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        var payment = Assert.Single(order.Payments);
        Assert.Equal(PaymentAttentionReason.None, payment.AttentionReason);
        Assert.Equal((null, null, null), (payment.ResolvedAt, payment.ResolvedBy, payment.ResolutionNote));
    }

    /// <summary>
    /// עדכון ה-Webhook הכללי של המוסד (בלי Status ובלי פרטי ההזמנה) ועסקה שנפתחה למזהה שאינו של אף הזמנה: הכללי לא
    /// נרשם (לחלון התשלום יש callback משלו); העסקה הלא מוכרת נרשמת לטיפול (NoMatchingOrder).
    /// </summary>
    [Fact]
    public async Task InstitutionWebhookIgnored_UnknownTransactionFlagged()
    {
        var client = fixture.Factory.CreateClient();
        var historyId = NedarimCallbacks.NewHistoryId();

        var general = await NedarimCallbacks.SendAsync(client, new Dictionary<string, string>
        {
            ["TransactionId"] = historyId, ["Amount"] = "100", ["Confirmation"] = "1", ["DebitIframe"] = "1",
        });
        var unknown = await NedarimCallbacks.SendAsync(client,
            NedarimCallbacks.Success("NO-SUCH-ORDER", Guid.NewGuid().ToString("N"), 100, historyId), "NO-SUCH-ORDER");

        Assert.Equal(HttpStatusCode.OK, general.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        await using var db = fixture.CreateDbContext();
        var payment = await db.PaymentTransactions.AsNoTracking().SingleAsync(p => p.ProviderTransactionId == historyId);
        Assert.Equal((null, PaymentAttentionReason.NoMatchingOrder), (payment.OrderId, payment.AttentionReason));
    }

    /// <summary>תשלום מוצלח בלי מזהה עסקה (ID): 400, ולא נשמר כלום.</summary>
    [Fact]
    public async Task MissingTransactionId_Returns400()
    {
        var response = await NedarimCallbacks.SendAsync(fixture.Factory.CreateClient(),
            new Dictionary<string, string> { ["Status"] = "OK", ["Amount"] = "100" }, "C-1");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// הלקוח שלח שוב מאותו סל (ההזמנה הראשונה בוטלה), אבל שילם בלשונית הישנה: התשלום נרשם לטיפול (PaidAfterCancel),
    /// וההזמנה החדשה נשארת ממתינה.
    /// </summary>
    [Fact]
    public async Task PaymentForReplacedOrder_IsFlagged()
    {
        var first = await CreateOrderAsync();
        var second = await first.Browser.PostAsJsonAsync("/api/orders", Form());
        var replacement = (await second.Content.ReadFromJsonAsync<CheckoutDto>())!;

        await CallbackAsync(first.Checkout);

        var old = await LoadOrderAsync(first.Checkout);
        Assert.Equal(OrderStatus.Cancelled, old.Status);
        Assert.Equal(PaymentAttentionReason.PaidAfterCancel, Assert.Single(old.Payments).AttentionReason);
        Assert.Equal(OrderStatus.PendingPayment, (await LoadOrderAsync(replacement)).Status);
    }

    /// <summary>
    /// תשלום וביטול אוטומטי (24 שעות) באותו רגע: בסוף אחד מהשניים בלבד. או שההזמנה שולמה ולא בוטלה, או שבוטלה
    /// והתשלום מסומן PaidAfterCancel. אף פעם לא שתיהן, ואף פעם תשלום שאבד.
    /// </summary>
    [Fact]
    public async Task PaymentRacingExpiry_EndsInOneConsistentState()
    {
        var pending = await CreateOrderAsync();
        await using var db = fixture.CreateDbContext();
        await db.Orders.Where(o => o.PublicToken == pending.Checkout.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-27)));

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var expiry = scope.ServiceProvider.GetRequiredService<Store.BL.Services.Orders.IOrderCommandService>();
        await Task.WhenAll(CallbackAsync(pending.Checkout), expiry.CancelExpiredPendingAsync(CancellationToken.None));

        var order = await LoadOrderAsync(pending.Checkout);
        var payment = Assert.Single(order.Payments);
        if (order.Status == OrderStatus.Paid)
        {
            Assert.Equal(PaymentAttentionReason.None, payment.AttentionReason);
            Assert.DoesNotContain(order.StatusHistory, h => h.NewStatus == OrderStatus.Cancelled);
        }
        else
        {
            Assert.Equal(OrderStatus.Cancelled, order.Status);
            Assert.Equal(PaymentAttentionReason.PaidAfterCancel, payment.AttentionReason);
            Assert.DoesNotContain(order.StatusHistory, h => h.NewStatus == OrderStatus.Paid);
        }
    }

    /// <summary>
    /// עמוד ההזמנה (F18): לפני התשלום "בעיבוד" בלי מספר תשלומים, ואחרי ה-callback "שולם" עם מספר התשלומים. הסיכום
    /// בלי כתובת ובלי טלפון, והמייל מוסתר חלקית.
    /// </summary>
    [Fact]
    public async Task StatusPage_ShowsProcessingThenPaid()
    {
        var pending = await CreateOrderAsync();
        var client = fixture.Factory.CreateClient();
        var url = $"/api/orders/{pending.Checkout.PublicToken}/status";

        var raw = await client.GetStringAsync(url);
        var before = (await client.GetFromJsonAsync<OrderStatusDto>(url))!;
        await CallbackAsync(pending.Checkout, (created, nonce) =>
            NedarimCallbacks.Success(created, nonce, pending.Checkout.Total, installments: 3));
        var after = (await client.GetFromJsonAsync<OrderStatusDto>(url))!;

        Assert.Equal((OrderPhases.Processing, (int?)null), (before.Phase, before.Installments));
        Assert.Equal(pending.Checkout.OrderNumber, before.OrderNumber);
        Assert.Equal("s***@example.com", before.MaskedEmail);
        Assert.Equal(pending.Quantity, Assert.Single(before.Items).Quantity);
        Assert.DoesNotContain("0501234567", raw);
        Assert.DoesNotContain("רבי עקיבא", raw);
        Assert.DoesNotContain("sara@", raw);
        Assert.DoesNotContain("כהן", raw);

        Assert.Equal((OrderPhases.Paid, (int?)3), (after.Phase, after.Installments));
        Assert.Equal(pending.Checkout.Total, after.Total);
    }

    /// <summary>
    /// הקישור עובד 30 יום: ביום ה-29 עוד 200 (בלי Cache), ביום ה-31 כבר 404, וטוקן שלא קיים 404.
    /// </summary>
    [Fact]
    public async Task StatusPage_LinkLifetime()
    {
        var pending = await CreateOrderAsync();
        await using var db = fixture.CreateDbContext();
        var client = fixture.Factory.CreateClient();
        var url = $"/api/orders/{pending.Checkout.PublicToken}/status";

        await SetCreatedAtAsync(db, pending, DateTime.UtcNow.AddDays(-29));
        var recent = await client.GetAsync(url);
        await SetCreatedAtAsync(db, pending, DateTime.UtcNow.AddDays(-31));
        var expired = await client.GetAsync(url);
        var unknown = await client.GetAsync($"/api/orders/{Guid.NewGuid()}/status");

        Assert.Equal(HttpStatusCode.OK, recent.StatusCode);
        Assert.True(recent.Headers.CacheControl?.NoStore);
        Assert.Equal(HttpStatusCode.NotFound, expired.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    /// <summary>הזמנה שבוטלה (למשל אחרי 24 שעות בלי תשלום): Cancelled, כדי שהדפדפן יפסיק לשאול.</summary>
    [Fact]
    public async Task StatusPage_CancelledOrder()
    {
        var pending = await CreateOrderAsync();
        await using var db = fixture.CreateDbContext();
        await db.Orders.Where(o => o.PublicToken == pending.Checkout.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

        var status = (await fixture.Factory.CreateClient()
            .GetFromJsonAsync<OrderStatusDto>($"/api/orders/{pending.Checkout.PublicToken}/status"))!;

        Assert.Equal(OrderPhases.Cancelled, status.Phase);
    }

    /// <summary>משנה את תאריך היצירה של ההזמנה.</summary>
    private static Task SetCreatedAtAsync(Store.DAL.AppDbContext db, PendingOrder pending, DateTime createdAt) =>
        db.Orders.Where(o => o.PublicToken == pending.Checkout.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, createdAt));

    /// <summary>תשלום על הזמנה שכבר בוטלה (אחרי 24 שעות): העסקה נשמרת לטיפול, וההזמנה נשארת מבוטלת (D14).</summary>
    [Fact]
    public async Task PaidAfterCancel_IsFlagged()
    {
        var pending = await CreateOrderAsync();
        await using var db = fixture.CreateDbContext();
        await db.Orders.Where(o => o.PublicToken == pending.Checkout.PublicToken)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

        await CallbackAsync(pending.Checkout);

        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(PaymentAttentionReason.PaidAfterCancel, Assert.Single(order.Payments).AttentionReason);
    }

    /// <summary>
    /// המלאי אזל בין ההזמנה לתשלום: הכסף התקבל, ולכן ההזמנה Paid, המלאי נשאר 0 (לא שלילי), והעסקה מסומנת
    /// OutOfStock לטיפול המנהלת (D14).
    /// </summary>
    [Fact]
    public async Task StockRanOut_PaidAndFlagged()
    {
        var pending = await CreateOrderAsync();
        await using var db = fixture.CreateDbContext();
        await db.ProductVariants.Where(v => v.Id == pending.VariantId).ExecuteUpdateAsync(s => s.SetProperty(v => v.Stock, 1));

        await CallbackAsync(pending.Checkout);

        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(PaymentAttentionReason.OutOfStock, Assert.Single(order.Payments).AttentionReason);
        Assert.Equal(0, await db.ProductVariants.Where(v => v.Id == pending.VariantId).Select(v => v.Stock).SingleAsync());
    }

    /// <summary>
    /// נדרים פלוס לא זמינה בקופה: ההזמנה נוצרת בלי חלון תשלום, ופתיחה מחדש מחזירה 503. כשהיא חוזרת, נפתחת עסקה אחת
    /// בלבד (פתיחה נוספת מחזירה את אותו חלון). אחרי התשלום 409, וטוקן לא מוכר 404.
    /// </summary>
    [Fact]
    public async Task OpenPayment_WhenNedarimComesBack()
    {
        fixture.Nedarim.Available = false;
        var pending = await CreateOrderAsync();
        Assert.Null(pending.Checkout.Payment.FrameUrl);
        var client = fixture.Factory.CreateClient();
        var url = $"/api/orders/{pending.Checkout.PublicToken}/payment";

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsync(url, null)).StatusCode);

        fixture.Nedarim.Available = true;
        var createdBefore = fixture.Nedarim.CreatedCount;
        var first = (await (await client.PostAsync(url, null)).Content.ReadFromJsonAsync<PaymentRequestDto>())!;
        var second = (await (await client.PostAsync(url, null)).Content.ReadFromJsonAsync<PaymentRequestDto>())!;

        Assert.NotNull(first.FrameUrl);
        Assert.Equal(first.FrameUrl, second.FrameUrl);
        Assert.Equal(createdBefore + 1, fixture.Nedarim.CreatedCount);

        await CallbackAsync(pending.Checkout);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/orders/{Guid.NewGuid()}/payment", null)).StatusCode);
    }

    /// <summary>
    /// ההתאמה מול ההיסטוריה (T-35): הסבב הראשון רק קובע נקודת התחלה (עסקאות ישנות לא נבדקות). אחריו: חיוב של האתר
    /// שה-callback שלו לא הגיע נקלט (MissingCallback) וההזמנה מסומנת כשולמה; עסקה שאינה של האתר (גם "הזמנה 3 כיסאות"),
    /// עסקה שבוטלה, ועסקה שה-callback שלה נקלט (CallBackId) מדולגות; עסקה זמנית נרשמת לטיפול בלי לסמן תשלום; חיוב שקרה
    /// לפני פחות מ-15 דקות עוצר את הסבב בלי לקדם את המזהה, והסבב הבא קולט אותו; סבב חוזר לא רושם שוב.
    /// </summary>
    [Fact]
    public async Task Reconciliation_RecordsPaymentsWithoutCallback()
    {
        var old = await CreateOrderAsync();
        var temporary = await CreateOrderAsync();
        var recent = await CreateOrderAsync();
        await using (var db = fixture.CreateDbContext())
        {
            await db.SiteSettings.Where(s => s.Key == PaymentReconciliationService.LastIdSetting).ExecuteDeleteAsync();
        }

        var start = DateTime.UtcNow.Ticks;
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(start, 500, 1, "0000", $"הזמנה {old.Checkout.OrderNumber}", null));
        var baseline = await RunReconciliationAsync();
        Assert.Equal((0, start), (baseline.Recorded, baseline.LastId));
        Assert.Empty((await LoadOrderAsync(old.Checkout)).Payments);

        var hourAgo = IsraelText(DateTime.UtcNow.AddHours(-1));
        var now = IsraelText(DateTime.UtcNow);
        var ids = Enumerable.Range(1, 7).Select(i => start + i).ToArray();
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[0], 180, 1, "1111", "תרומה לבית הכנסת", null, hourAgo));
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[1], old.Checkout.Total, 4, "2222", $"הזמנה {old.Checkout.OrderNumber}", null, hourAgo));
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[2], recent.Checkout.Total, 1, "3333", $"הזמנה {recent.Checkout.OrderNumber} כיסאות", null, hourAgo));
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[3], 0, 1, "4444", $"הזמנה {recent.Checkout.OrderNumber}", null, hourAgo));
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[4], recent.Checkout.Total, 1, "5555", $"הזמנה {recent.Checkout.OrderNumber}",
            recent.Checkout.OrderNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), hourAgo));
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[5], temporary.Checkout.Total, 1, null, $"הזמנה {temporary.Checkout.OrderNumber}", null, hourAgo, 2));
        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[6], recent.Checkout.Total, 1, "6666", $"הזמנה {recent.Checkout.OrderNumber}", null, now));

        var first = await RunReconciliationAsync();

        Assert.Equal((2, ids[5]), (first.Recorded, first.LastId));
        var notCharged = await LoadOrderAsync(temporary.Checkout);
        Assert.Equal(OrderStatus.PendingPayment, notCharged.Status);
        Assert.Equal(PaymentAttentionReason.TemporaryTransaction, Assert.Single(notCharged.Payments).AttentionReason);
        var paid = await LoadOrderAsync(old.Checkout);
        Assert.Equal(OrderStatus.Paid, paid.Status);
        Assert.Equal(4, paid.Installments);
        var payment = Assert.Single(paid.Payments);
        Assert.Equal((PaymentSource.Reconciliation, PaymentAttentionReason.MissingCallback, "2222"),
            (payment.Source, payment.AttentionReason, payment.ApprovalNumber));
        Assert.Contains(paid.StatusHistory, h => h.NewStatus == OrderStatus.Paid && h.ChangedBy == PaymentCallbackService.ReconciliationActor);
        Assert.Empty((await LoadOrderAsync(recent.Checkout)).Payments);

        fixture.Nedarim.AddHistory(new NedarimHistoryRow(ids[6], recent.Checkout.Total, 1, "6666", $"הזמנה {recent.Checkout.OrderNumber}", null,
            hourAgo));

        var second = await RunReconciliationAsync();
        var third = await RunReconciliationAsync();

        Assert.Equal((1, ids[6]), (second.Recorded, second.LastId));
        Assert.Equal(OrderStatus.Paid, (await LoadOrderAsync(recent.Checkout)).Status);
        Assert.Equal(0, third.Recorded);
    }

    /// <summary>זמן בפורמט של היסטוריית נדרים פלוס (שעון ישראל).</summary>
    private static string IsraelText(DateTime utc) =>
        Store.BL.Domain.IsraelTime.FromUtc(utc).ToString("dd/MM/yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// callback שמגיע אחרי שההתאמה כבר קלטה את התשלום — באותו מזהה, או במזהה אחר (כמו בביט): ההתראה MissingCallback
    /// נסגרת, ואין עסקה כפולה.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CallbackAfterReconciliation_ConfirmsIt(bool sameId)
    {
        var pending = await CreateOrderAsync();
        var historyId = NedarimCallbacks.NewHistoryId();
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPaymentCallbackService>().HandleAsync(new Store.BL.Dtos.Payments.PaymentNotification(
                historyId, null, true, pending.Checkout.Total, 1, null, "7777", "{}", PaymentSource.Reconciliation,
                pending.Checkout.OrderNumber), CancellationToken.None);
        }

        Assert.Equal(PaymentAttentionReason.MissingCallback, Assert.Single((await LoadOrderAsync(pending.Checkout)).Payments).AttentionReason);

        var response = await CallbackAsync(pending.Checkout, (created, nonce) =>
            NedarimCallbacks.Success(created, nonce, pending.Checkout.Total, sameId ? historyId : null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(PaymentAttentionReason.None, Assert.Single(order.Payments).AttentionReason);
    }

    /// <summary>
    /// OK בלי מספר אישור בכרטיס = עסקה זמנית שעוד לא חויבה: נרשמת לטיפול וההזמנה לא משולמת. בביט אין מספר אישור, ולכן
    /// אותו מצב שם הוא תשלום רגיל.
    /// </summary>
    [Theory]
    [InlineData("Card", OrderStatus.PendingPayment, PaymentAttentionReason.TemporaryTransaction)]
    [InlineData("Bit", OrderStatus.Paid, PaymentAttentionReason.None)]
    public async Task NoConfirmation_DependsOnPaymentMethod(string method, OrderStatus status, PaymentAttentionReason reason)
    {
        var pending = await CreateOrderAsync();

        await CallbackAsync(pending.Checkout, (created, nonce) =>
        {
            var body = (Dictionary<string, string>)NedarimCallbacks.Success(created, nonce, pending.Checkout.Total);
            body.Remove("Confirmation");
            body["PaymentMethod"] = method;
            return body;
        });

        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(status, order.Status);
        Assert.Equal(reason, Assert.Single(order.Payments).AttentionReason);
    }

    /// <summary>מזהה בכתובת ששונה מזה שבגוף החתום: לא ברור לאיזו הזמנה העסקה שייכת, ולכן היא נרשמת לטיפול בלבד.</summary>
    [Fact]
    public async Task CreatedIdInUrlDifferentFromBody_IsFlagged()
    {
        var target = await CreateOrderAsync();
        var other = await CreateOrderAsync();
        var (created, nonce) = await NedarimCallbacks.PaymentOfAsync(fixture, target.Checkout);
        var (otherCreated, _) = await NedarimCallbacks.PaymentOfAsync(fixture, other.Checkout);

        var response = await NedarimCallbacks.SendAsync(fixture.Factory.CreateClient(),
            NedarimCallbacks.Success(otherCreated, nonce, target.Checkout.Total), created);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrderStatus.PendingPayment, (await LoadOrderAsync(target.Checkout)).Status);
        Assert.Equal(OrderStatus.PendingPayment, (await LoadOrderAsync(other.Checkout)).Status);
    }

    /// <summary>שתי פתיחות מחדש במקביל לאותה הזמנה: שתיהן מחזירות את אותו חלון, וההזמנה שומרת עסקה אחת.</summary>
    [Fact]
    public async Task OpenPayment_InParallel_ReturnsOneWindow()
    {
        fixture.Nedarim.Available = false;
        var pending = await CreateOrderAsync();
        fixture.Nedarim.Available = true;
        var client = fixture.Factory.CreateClient();
        var url = $"/api/orders/{pending.Checkout.PublicToken}/payment";

        var responses = await Task.WhenAll(client.PostAsync(url, null), client.PostAsync(url, null));

        var windows = await Task.WhenAll(responses.Select(r => r.Content.ReadFromJsonAsync<PaymentRequestDto>()));
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var (createdId, _) = await NedarimCallbacks.PaymentOfAsync(fixture, pending.Checkout);
        Assert.All(windows, w => Assert.Contains($"TransactionId={createdId}", w!.FrameUrl));
    }

    /// <summary>סבב התאמה אחד, דרך השירות.</summary>
    private async Task<ReconciliationSummary> RunReconciliationAsync()
    {
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>().RunAsync(CancellationToken.None);
    }
}
