using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Domain;
using Store.BL.Dtos.Admin;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.BL.Dtos.Payments;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות התאמת התשלומים (T-45, F34) מול API ומסד אמיתיים: רשימת התשלומים לטיפול עם הזמנה ובלי, סגירת התראה עם
/// הערה רשות, 409 ו-422, עמודת התשלום ברשימת ההזמנות, לוח הבקרה, והרשאות.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminPaymentsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static bool _seeded;
    private readonly List<int> _added = [];
    private HttpClient _admin = null!;

    /// <summary>נתוני בדיקה פעם אחת למחלקה (אם המסד עוד ריק), ודפדפן מנהלת מחובר לכל בדיקה.</summary>
    public async Task InitializeAsync()
    {
        if (!_seeded)
        {
            await using var db = fixture.CreateDbContext();
            if (!await db.Orders.AnyAsync(o => o.PaidAt != null))
            {
                await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
            }

            _seeded = true;
        }

        _admin = await fixture.CreateAdminClientAsync();
    }

    /// <summary>סוגר את דפדפן המנהלת ומוחק את העסקאות שהבדיקה הוסיפה, כדי שלא ישפיעו על בדיקות אחרות.</summary>
    public async Task DisposeAsync()
    {
        _admin.Dispose();
        await using var db = fixture.CreateDbContext();
        await db.PaymentTransactions.Where(p => _added.Contains(p.Id)).ExecuteDeleteAsync();
    }

    /// <summary>הזמנה פעילה ששולמה (לא בוטלה ולא הוחזרה), בלי התראת תשלום פתוחה.</summary>
    private async Task<Order> PaidOrderAsync()
    {
        await using var db = fixture.CreateDbContext();
        return await db.Orders.AsNoTracking()
            .Where(o => o.PaidAt != null && OrderStatusTransitions.Active.Contains(o.Status)
                        && !o.Payments.Any(p => p.AttentionReason != PaymentAttentionReason.None && p.ResolvedAt == null))
            .OrderByDescending(o => o.Id)
            .FirstAsync();
    }

    /// <summary>
    /// מוסיף עסקה ישירות למסד. ReceivedAt בעתיד, כדי שהעסקה תהיה בראש הרשימה (מהחדשה לישנה) גם כשיש עסקאות מהזרע.
    /// </summary>
    private async Task<PaymentTransaction> AddPaymentAsync(int? orderId, PaymentAttentionReason reason, decimal amount = 1500m)
    {
        await using var db = fixture.CreateDbContext();
        var payment = new PaymentTransaction
        {
            OrderId = orderId,
            ProviderTransactionId = $"T{Guid.NewGuid():N}",
            Amount = amount,
            Installments = 3,
            ApprovalNumber = "123456",
            Status = PaymentTransactionStatus.Approved,
            Source = PaymentSource.Callback,
            AttentionReason = reason,
            ReceivedAt = DateTime.UtcNow.AddYears(1),
        };
        db.PaymentTransactions.Add(payment);
        await db.SaveChangesAsync();
        _added.Add(payment.Id);
        return payment;
    }

    /// <summary>עמוד הרשימה הראשון לפי המצב.</summary>
    private async Task<PagedResult<AdminPaymentDto>> ListAsync(string query = "") =>
        (await _admin.GetFromJsonAsync<PagedResult<AdminPaymentDto>>($"/api/admin/payments?pageSize=100&{query}"))!;

    /// <summary>עסקה אחת דרך ה-API.</summary>
    private async Task<AdminPaymentDto> GetAsync(int id) =>
        (await _admin.GetFromJsonAsync<AdminPaymentDto>($"/api/admin/payments/{id}"))!;

    /// <summary>שליחת סגירת התראה.</summary>
    private Task<HttpResponseMessage> ResolveAsync(int id, string rowVersion, string? note = null) =>
        _admin.PatchAsJsonAsync($"/api/admin/payments/{id}/resolve", new ResolvePaymentRequest(rowVersion, note));

    /// <summary>שורת ההזמנה ברשימת ההזמנות בניהול.</summary>
    private async Task<AdminOrderListItemDto> OrderRowAsync(int orderNumber)
    {
        var page = await _admin.GetFromJsonAsync<PagedResult<AdminOrderListItemDto>>(
            $"/api/admin/orders?status=all&q={orderNumber}");
        return Assert.Single(page!.Items, o => o.OrderNumber == orderNumber);
    }

    /// <summary>
    /// ברירת המחדל מציגה התראות פתוחות, עם הזמנה ובלי, ולא עסקאות תקינות. אחרי סגירה (עם הערה) ההתראה עוברת
    /// לרשימת "טופלו", נשמרים מי סגר ומתי, וההערה נשמרת בלי רווחים מסביב.
    /// </summary>
    [Fact]
    public async Task List_ShowsOpenAlerts_ResolveMovesThemToResolved()
    {
        var order = await PaidOrderAsync();
        var duplicate = await AddPaymentAsync(order.Id, PaymentAttentionReason.DuplicatePayment);
        var orphan = await AddPaymentAsync(null, PaymentAttentionReason.NoMatchingOrder);
        var normal = await AddPaymentAsync(order.Id, PaymentAttentionReason.None);

        var open = await ListAsync();
        var listed = Assert.Single(open.Items, p => p.Id == duplicate.Id);
        Assert.Equal((order.Id, order.OrderNumber, "DuplicatePayment", true, "Callback"),
            (listed.OrderId, listed.OrderNumber, listed.AttentionReason, listed.NeedsAttention, listed.Source));
        var orphanRow = Assert.Single(open.Items, p => p.Id == orphan.Id);
        Assert.Null(orphanRow.OrderId);
        Assert.Null(orphanRow.OrderNumber);
        Assert.DoesNotContain(open.Items, p => p.Id == normal.Id);

        var response = await ResolveAsync(orphan.Id, orphanRow.RowVersion, "  הוחזר בנדרים פלוס  ");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = (await response.Content.ReadFromJsonAsync<AdminPaymentDto>())!;
        Assert.False(resolved.NeedsAttention);
        Assert.NotNull(resolved.ResolvedAt);
        Assert.False(string.IsNullOrEmpty(resolved.ResolvedBy));
        Assert.Equal("הוחזר בנדרים פלוס", resolved.ResolutionNote);
        Assert.NotEqual(orphanRow.RowVersion, resolved.RowVersion);

        Assert.DoesNotContain((await ListAsync()).Items, p => p.Id == orphan.Id);
        Assert.Contains((await ListAsync("state=resolved")).Items, p => p.Id == orphan.Id);
        var all = await ListAsync("state=all");
        Assert.Contains(all.Items, p => p.Id == orphan.Id);
        Assert.Contains(all.Items, p => p.Id == duplicate.Id);
        Assert.DoesNotContain(all.Items, p => p.Id == normal.Id);

        // ניקוי: שהעסקה הפתוחה לא תשפיע על בדיקות אחרות.
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(duplicate.Id, listed.RowVersion)).StatusCode);
    }

    /// <summary>סגירה בלי הערה מותרת, וההערה נשארת ריקה. גם הערה של רווחים בלבד נשמרת כריקה.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Resolve_WithoutNote_IsAllowed(string? note)
    {
        var payment = await AddPaymentAsync(null, PaymentAttentionReason.NonceMismatch);

        var response = await ResolveAsync(payment.Id, (await GetAsync(payment.Id)).RowVersion, note);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var resolved = (await response.Content.ReadFromJsonAsync<AdminPaymentDto>())!;
        Assert.Null(resolved.ResolutionNote);
        Assert.NotNull(resolved.ResolvedAt);
    }

    /// <summary>
    /// RowVersion ישן מחזיר 409 עם המצב העדכני; סגירה חוזרת עם ה-RowVersion החדש מחזירה 422; עסקה תקינה 422;
    /// עסקה שלא קיימת 404.
    /// </summary>
    [Fact]
    public async Task Resolve_StaleAlreadyResolvedNormalOrMissing()
    {
        var payment = await AddPaymentAsync(null, PaymentAttentionReason.PaidAfterCancel);
        var stale = (await GetAsync(payment.Id)).RowVersion;
        var first = (await (await ResolveAsync(payment.Id, stale)).Content.ReadFromJsonAsync<AdminPaymentDto>())!;

        var conflict = await ResolveAsync(payment.Id, stale, "שוב");
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using (var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync()))
        {
            var current = problem.RootElement.GetProperty("current");
            Assert.Equal(first.RowVersion, current.GetProperty("rowVersion").GetString());
            Assert.False(current.GetProperty("needsAttention").GetBoolean());
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await ResolveAsync(payment.Id, first.RowVersion)).StatusCode);

        var normal = await AddPaymentAsync(null, PaymentAttentionReason.None);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await ResolveAsync(normal.Id, (await GetAsync(normal.Id)).RowVersion)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await ResolveAsync(int.MaxValue, first.RowVersion)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/payments/{int.MaxValue}")).StatusCode);
    }

    /// <summary>
    /// callback שמעדכן את העסקה אחרי שהמנהלת טענה אותה משנה את ה-RowVersion, ולכן הסגירה מקבלת 409 ולא דורסת אותו.
    /// </summary>
    [Fact]
    public async Task Resolve_AfterConcurrentChange_Returns409()
    {
        var payment = await AddPaymentAsync(null, PaymentAttentionReason.NoMatchingOrder);
        var loaded = (await GetAsync(payment.Id)).RowVersion;

        await using (var db = fixture.CreateDbContext())
        {
            var tracked = await db.PaymentTransactions.FirstAsync(p => p.Id == payment.Id);
            tracked.ApprovalNumber = "654321";
            await db.SaveChangesAsync();
        }

        var response = await ResolveAsync(payment.Id, loaded);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True((await GetAsync(payment.Id)).NeedsAttention);
        Assert.Equal(HttpStatusCode.OK,
            (await ResolveAsync(payment.Id, (await GetAsync(payment.Id)).RowVersion)).StatusCode);
    }

    /// <summary>
    /// עמודת התשלום ברשימת ההזמנות: הזמנה ששולמה מציגה Approved עם מספר התשלומים; התראה פתוחה מציגה NeedsAttention;
    /// במסך ההזמנה העסקה מגיעה עם מזהה ו-RowVersion, ואפשר לסגור אותה משם; אחרי הסגירה העמודה חוזרת ל-Approved.
    /// </summary>
    [Fact]
    public async Task OrderList_ShowsPaymentState()
    {
        var order = await PaidOrderAsync();
        var before = await OrderRowAsync(order.OrderNumber);
        Assert.Equal(("Approved", order.Installments), (before.PaymentState, before.Installments));

        var payment = await AddPaymentAsync(order.Id, PaymentAttentionReason.AmountMismatch, amount: 1m);
        var flagged = await OrderRowAsync(order.OrderNumber);
        Assert.Equal("NeedsAttention", flagged.PaymentState);
        Assert.True(flagged.NeedsAttention);

        var details = (await _admin.GetFromJsonAsync<AdminOrderDetailsDto>($"/api/admin/orders/{order.Id}"))!;
        var fromDetails = Assert.Single(details.Payments, p => p.Id == payment.Id);
        Assert.Equal((order.Id, order.OrderNumber, true), (fromDetails.OrderId, fromDetails.OrderNumber, fromDetails.NeedsAttention));

        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(payment.Id, fromDetails.RowVersion, "תוקן")).StatusCode);
        Assert.Equal("Approved", (await OrderRowAsync(order.OrderNumber)).PaymentState);
    }

    /// <summary>
    /// הזמנה שממתינה לתשלום מוצגת Pending, הזמנה שבוטלה בלי תשלום None, והזמנה ששולמה ובוטלה או הוחזרה PaidCancelled.
    /// </summary>
    [Fact]
    public async Task OrderList_UnpaidStates()
    {
        await using var db = fixture.CreateDbContext();
        var pending = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.PendingPayment && !o.Payments.Any()).Select(o => o.OrderNumber).FirstOrDefaultAsync();
        var cancelled = await db.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.Cancelled && o.PaidAt == null && !o.Payments.Any())
            .Select(o => o.OrderNumber).FirstOrDefaultAsync();

        if (pending != 0)
        {
            Assert.Equal("Pending", (await OrderRowAsync(pending)).PaymentState);
        }

        if (cancelled != 0)
        {
            Assert.Equal("None", (await OrderRowAsync(cancelled)).PaymentState);
        }

        Assert.True(pending != 0 || cancelled != 0, "The seed should contain unpaid orders.");

        var paidCancelled = await db.Orders.AsNoTracking()
            .Where(o => (o.Status == OrderStatus.Cancelled || o.Status == OrderStatus.Returned) && o.PaidAt != null
                        && !o.Payments.Any(p => p.AttentionReason != PaymentAttentionReason.None && p.ResolvedAt == null))
            .Select(o => o.OrderNumber).FirstOrDefaultAsync();
        Assert.NotEqual(0, paidCancelled);
        Assert.Equal("PaidCancelled", (await OrderRowAsync(paidCancelled)).PaymentState);
    }

    /// <summary>סגירת התראה מורידה מיד את הכרטיס "תשלומים לטיפול" בלוח הבקרה (ה-Cache מתנקה).</summary>
    [Fact]
    public async Task Resolve_UpdatesDashboard()
    {
        var payment = await AddPaymentAsync(null, PaymentAttentionReason.NoMatchingOrder);
        // הוספה ישירה למסד לא מנקה את ה-Cache; הסגירה הראשונה (של עסקה אחרת) כן.
        var other = await AddPaymentAsync(null, PaymentAttentionReason.NoMatchingOrder);
        await ResolveAsync(other.Id, (await GetAsync(other.Id)).RowVersion);
        var before = (await _admin.GetFromJsonAsync<DashboardStatsDto>("/api/admin/dashboard"))!.PaymentsNeedingAttention;

        await ResolveAsync(payment.Id, (await GetAsync(payment.Id)).RowVersion);

        var after = (await _admin.GetFromJsonAsync<DashboardStatsDto>("/api/admin/dashboard"))!.PaymentsNeedingAttention;
        Assert.Equal(before - 1, after);
    }

    /// <summary>מצב לא מוכר, גודל עמוד מעל 100, הערה ארוכה ו-RowVersion לא תקין: 400.</summary>
    [Fact]
    public async Task InvalidRequests_Return400()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/payments?state=closed")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/payments?pageSize=500")).StatusCode);

        var payment = await AddPaymentAsync(null, PaymentAttentionReason.NoMatchingOrder);
        var rowVersion = (await GetAsync(payment.Id)).RowVersion;
        Assert.Equal(HttpStatusCode.BadRequest, (await ResolveAsync(payment.Id, rowVersion, new string('א', 501))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ResolveAsync(payment.Id, "not-base64")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(payment.Id, rowVersion)).StatusCode);
    }

    /// <summary>לקוח מחובר מקבל 403 ואורח 401, ברשימה ובסגירה.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();
        var request = new ResolvePaymentRequest("AAAAAAAAAAA=", null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/payments")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await customer.PatchAsJsonAsync("/api/admin/payments/1/resolve", request)).StatusCode);
    }
}
