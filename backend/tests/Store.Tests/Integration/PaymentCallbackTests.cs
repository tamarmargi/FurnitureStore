using System.Net;
using System.Net.Http.Json;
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
/// בדיקות ה-callback של התשלום (T-34, R5, D14) מול המסד ונדרים פלוס מדומה: תשלום תקין, כפילות, סכום שונה,
/// טוקן שגוי, עסקה לא מאומתת, תשלום אחרי ביטול, ומלאי שאזל.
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

    /// <summary>כל בדיקה עובדת על וריאציות והזמנות משלה.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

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

    /// <summary>דפדפן חדש עם 2 יחידות בסל, והזמנה ממתינה לתשלום ממנו.</summary>
    private async Task<PendingOrder> CreateOrderAsync()
    {
        var variant = await NextVariantAsync();
        var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        await browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = variant.Id, Quantity = 2 });
        var response = await browser.PostAsJsonAsync("/api/orders", new CreateOrderRequest
        {
            FirstName = "שרה",
            LastName = "כהן",
            Phone = "0501234567",
            Email = "sara@example.com",
            City = "בני ברק",
            Street = "רבי עקיבא 10",
            AcceptTerms = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return new PendingOrder(browser, (await response.Content.ReadFromJsonAsync<CheckoutDto>())!, variant.Id, 2);
    }

    /// <summary>רושם עסקה בנדרים פלוס המדומה לפי נתוני ההזמנה, עם שינויים אופציונליים.</summary>
    private string AddTransaction(CheckoutDto checkout, bool approved = true, decimal? amount = null, string? param2 = null,
        bool providerReturnsParams = true)
    {
        var id = $"T{Guid.NewGuid():N}";
        fixture.Nedarim.Add(new NedarimTransaction(id, approved, amount ?? checkout.Payment.Amount, 3, "A123",
            providerReturnsParams ? checkout.Payment.Param1 : null,
            providerReturnsParams ? param2 ?? checkout.Payment.Param2 : null));
        return id;
    }

    /// <summary>שולח callback כמו נדרים פלוס: טופס עם מזהה העסקה, הפרמטרים והסכום.</summary>
    private Task<HttpResponseMessage> CallbackAsync(string transactionId, CheckoutDto checkout, string? param2 = null) =>
        fixture.Factory.CreateClient().PostAsync("/api/payments/nedarim/callback", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["TransactionId"] = transactionId,
                ["Param1"] = checkout.Payment.Param1,
                ["Param2"] = param2 ?? checkout.Payment.Param2,
                ["Amount"] = checkout.Payment.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["LastNum"] = "4580",
            }));

    /// <summary>ההזמנה מהמסד, עם ההיסטוריה והעסקאות.</summary>
    private async Task<Order> LoadOrderAsync(CheckoutDto checkout)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Orders.AsNoTracking().Include(o => o.StatusHistory).Include(o => o.Payments)
            .SingleAsync(o => o.PublicToken == checkout.PublicToken);
    }

    /// <summary>
    /// תשלום תקין: ההזמנה Paid עם Audit ומספר התשלומים, המלאי יורד ו-SalesCount עולה, הפריטים שהוזמנו יוצאים מהסל
    /// (פריט שנוסף אחרי ההזמנה נשאר), ושני מיילים בתור. ספרות הכרטיס לא נשמרות בעסקה.
    /// </summary>
    [Fact]
    public async Task ValidCallback_MarksPaidAndUpdatesEverything()
    {
        var pending = await CreateOrderAsync();
        var extra = await NextVariantAsync();
        await pending.Browser.PostAsJsonAsync("/api/cart/items", new AddCartItemRequest { VariantId = extra.Id });
        await using var db = fixture.CreateDbContext();
        var before = await db.ProductVariants.AsNoTracking().Include(v => v.Product).SingleAsync(v => v.Id == pending.VariantId);

        var response = await CallbackAsync(AddTransaction(pending.Checkout), pending.Checkout);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.NotNull(order.PaidAt);
        Assert.Equal(3, order.Installments);
        Assert.Contains(order.StatusHistory, h => h.NewStatus == OrderStatus.Paid && h.ChangedBy == PaymentCallbackService.CallbackActor);
        var payment = Assert.Single(order.Payments);
        Assert.Equal((PaymentTransactionStatus.Approved, PaymentAttentionReason.None), (payment.Status, payment.AttentionReason));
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
        var transactionId = AddTransaction(pending.Checkout);
        await using var db = fixture.CreateDbContext();
        var stockBefore = await db.ProductVariants.Where(v => v.Id == pending.VariantId).Select(v => v.Stock).SingleAsync();

        var responses = await Task.WhenAll(
            CallbackAsync(transactionId, pending.Checkout),
            CallbackAsync(transactionId, pending.Checkout));
        var third = await CallbackAsync(transactionId, pending.Checkout);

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
    /// מקרים שבהם ההזמנה לא מסומנת כשולמה, אבל העסקה נשמרת עם הסטטוס והסיבה: נדחתה, סכום שונה, וטוקן שגוי
    /// (ניסיון לזייף callback עם מספר הזמנה אחר). סכום שונה וטוקן שגוי מסומנים לטיפול המנהלת.
    /// </summary>
    [Theory]
    [InlineData("rejected", PaymentTransactionStatus.Rejected, PaymentAttentionReason.None)]
    [InlineData("amount", PaymentTransactionStatus.AmountMismatch, PaymentAttentionReason.AmountMismatch)]
    [InlineData("nonce", PaymentTransactionStatus.Approved, PaymentAttentionReason.NonceMismatch)]
    public async Task NotPaid_RecordsTransaction(string scenario, PaymentTransactionStatus status, PaymentAttentionReason reason)
    {
        var pending = await CreateOrderAsync();
        var transactionId = scenario switch
        {
            "rejected" => AddTransaction(pending.Checkout, approved: false),
            "amount" => AddTransaction(pending.Checkout, amount: pending.Checkout.Total - 1),
            _ => AddTransaction(pending.Checkout, param2: Guid.NewGuid().ToString("N")),
        };

        var response = await CallbackAsync(transactionId, pending.Checkout);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.PendingPayment, order.Status);
        var payment = Assert.Single(order.Payments);
        Assert.Equal((status, reason), (payment.Status, payment.AttentionReason));
    }

    /// <summary>
    /// נדרים פלוס לא מאשרת עדיין את העסקה (לא זמינה, או שאין חיבור): 503 ולא נשמר כלום, כדי שהניסיון הבא יוכל לסמן
    /// את ההזמנה כשולמה. כשהעסקה מאומתת, אותו callback מסמן אותה כשולמה.
    /// </summary>
    [Fact]
    public async Task Unverified_RetriesUntilVerified()
    {
        var pending = await CreateOrderAsync();
        var transactionId = $"T{Guid.NewGuid():N}";

        var first = await CallbackAsync(transactionId, pending.Checkout);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, first.StatusCode);
        Assert.Empty((await LoadOrderAsync(pending.Checkout)).Payments);

        fixture.Nedarim.Add(new NedarimTransaction(transactionId, true, pending.Checkout.Total, 1, "A1",
            pending.Checkout.Payment.Param1, pending.Checkout.Payment.Param2));
        var second = await CallbackAsync(transactionId, pending.Checkout);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(OrderStatus.Paid, (await LoadOrderAsync(pending.Checkout)).Status);
    }

    /// <summary>
    /// callback מזויף שהגיע ראשון עם מזהה עסקה אמיתי וטוקן שגוי (כשנדרים פלוס לא מחזירה את הפרמטרים): העסקה
    /// נרשמת לטיפול, וה-callback האמיתי שמגיע אחריו עדיין מסמן את ההזמנה כשולמה, בלי עסקה כפולה.
    /// </summary>
    [Fact]
    public async Task ForgedFirstCallback_DoesNotBlockRealOne()
    {
        var pending = await CreateOrderAsync();
        var transactionId = AddTransaction(pending.Checkout, providerReturnsParams: false);

        await CallbackAsync(transactionId, pending.Checkout, param2: Guid.NewGuid().ToString("N"));
        Assert.Equal(PaymentAttentionReason.NonceMismatch, Assert.Single((await LoadOrderAsync(pending.Checkout)).Payments).AttentionReason);

        await CallbackAsync(transactionId, pending.Checkout);

        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(PaymentAttentionReason.None, Assert.Single(order.Payments).AttentionReason);
    }

    /// <summary>
    /// אותו תרחיש, אבל המנהלת כבר סגרה את ההתראה על ה-callback המזויף (T-45): ה-callback האמיתי עדיין מסמן את ההזמנה
    /// כשולמה, והסגירה הקודמת נמחקת מהעסקה.
    /// </summary>
    [Fact]
    public async Task ForgedFirstCallback_ResolvedByAdmin_RealOneStillPays()
    {
        var pending = await CreateOrderAsync();
        var transactionId = AddTransaction(pending.Checkout, providerReturnsParams: false);
        await CallbackAsync(transactionId, pending.Checkout, param2: Guid.NewGuid().ToString("N"));

        await using (var db = fixture.CreateDbContext())
        {
            var forged = await db.PaymentTransactions.SingleAsync(p => p.ProviderTransactionId == transactionId);
            forged.ResolvedAt = DateTime.UtcNow;
            forged.ResolvedBy = "admin@example.com";
            forged.ResolutionNote = "נבדק";
            await db.SaveChangesAsync();
        }

        var response = await CallbackAsync(transactionId, pending.Checkout);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        var payment = Assert.Single(order.Payments);
        Assert.Equal(PaymentAttentionReason.None, payment.AttentionReason);
        Assert.Equal((null, null, null), (payment.ResolvedAt, payment.ResolvedBy, payment.ResolutionNote));
    }

    /// <summary>
    /// הלקוח שלח שוב מאותו סל (ההזמנה הראשונה בוטלה), אבל שילם בלשונית הישנה: התשלום נרשם לטיפול (PaidAfterCancel),
    /// וההזמנה החדשה נשארת ממתינה.
    /// </summary>
    [Fact]
    public async Task PaymentForReplacedOrder_IsFlagged()
    {
        var first = await CreateOrderAsync();
        var second = await first.Browser.PostAsJsonAsync("/api/orders", new CreateOrderRequest
        {
            FirstName = "שרה", LastName = "כהן", Phone = "0501234567", Email = "sara@example.com",
            City = "בני ברק", Street = "רבי עקיבא 10", AcceptTerms = true,
        });
        var replacement = (await second.Content.ReadFromJsonAsync<CheckoutDto>())!;

        await CallbackAsync(AddTransaction(first.Checkout), first.Checkout);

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
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, DateTime.UtcNow.AddHours(-25)));
        var transactionId = AddTransaction(pending.Checkout);

        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var expiry = scope.ServiceProvider.GetRequiredService<Store.BL.Services.Orders.IOrderCommandService>();
        await Task.WhenAll(
            CallbackAsync(transactionId, pending.Checkout),
            expiry.CancelExpiredPendingAsync(CancellationToken.None));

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
        await CallbackAsync(AddTransaction(pending.Checkout), pending.Checkout);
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

        await CallbackAsync(AddTransaction(pending.Checkout), pending.Checkout);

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

        await CallbackAsync(AddTransaction(pending.Checkout), pending.Checkout);

        var order = await LoadOrderAsync(pending.Checkout);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(PaymentAttentionReason.OutOfStock, Assert.Single(order.Payments).AttentionReason);
        Assert.Equal(0, await db.ProductVariants.Where(v => v.Id == pending.VariantId).Select(v => v.Stock).SingleAsync());
    }

    /// <summary>callback בפורמט JSON מטופל כמו טופס.</summary>
    [Fact]
    public async Task JsonCallback_Works()
    {
        var pending = await CreateOrderAsync();
        var transactionId = AddTransaction(pending.Checkout);

        var response = await fixture.Factory.CreateClient().PostAsJsonAsync("/api/payments/nedarim/callback", new
        {
            TransactionId = transactionId,
            pending.Checkout.Payment.Param1,
            pending.Checkout.Payment.Param2,
            Amount = pending.Checkout.Payment.Amount,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OrderStatus.Paid, (await LoadOrderAsync(pending.Checkout)).Status);
    }

    /// <summary>בלי מזהה עסקה: 400, ולא נשמר כלום.</summary>
    [Fact]
    public async Task MissingTransactionId_Returns400()
    {
        var response = await fixture.Factory.CreateClient().PostAsync("/api/payments/nedarim/callback",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Param1"] = "10421" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
