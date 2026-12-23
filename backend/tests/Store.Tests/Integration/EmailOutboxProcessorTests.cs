using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Store.BL;
using Store.BL.Services.Email;
using Store.DAL.Entities;
using Store.DAL.External.Email;
using Store.DAL.Repositories;

namespace Store.Tests.Integration;

/// <summary>בדיקות שליחת המיילים מהתור: הצלחה, ניסיון חוזר, וכישלון סופי.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class EmailOutboxProcessorTests(ApiFixture fixture)
{
    // המיילים שהבדיקה הנוכחית הכניסה לתור (מופע חדש של המחלקה לכל בדיקה).
    private readonly List<long> _enqueued = [];

    /// <summary>מייל שנשלח מסומן Sent, והנתונים (שיכולים לכלול סוד) נמחקים מהטבלה.</summary>
    [Fact]
    public async Task Process_Success_MarksSentAndClearsPayload()
    {
        var sender = new CapturingSender();
        var id = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "123456" });

        await RunProcessorAsync(sender);

        var message = await LoadAsync(id);
        Assert.Equal(EmailStatus.Sent, message.Status);
        Assert.NotNull(message.SentAt);
        Assert.Equal("{}", message.PayloadJson);
        var sent = Assert.Single(sender.Sent, m => m.HtmlBody.Contains("123456"));
        Assert.Contains("בס\"ד", sent.HtmlBody);
    }

    /// <summary>מייל ללקוח (איפוס סיסמה) נשלח עם פרטי החנות בתחתית; קוד כניסה נשלח בלעדיהם (D69).</summary>
    [Fact]
    public async Task Process_CustomerEmail_EndsWithStoreDetails()
    {
        var sender = new CapturingSender();
        await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["url"] = "https://shop.test/reset-55" },
            EmailTemplateNames.PasswordReset);
        await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "565656" });

        await RunProcessorAsync(sender);

        var reset = Assert.Single(sender.Sent, m => m.HtmlBody.Contains("reset-55"));
        Assert.Contains("href=\"tel:031234567\"", reset.HtmlBody);
        Assert.Contains("בואו לאולם התצוגה בהרצל 1", reset.HtmlBody);
        Assert.Contains(">shop.test</a>", reset.HtmlBody);
        var code = Assert.Single(sender.Sent, m => m.HtmlBody.Contains("565656"));
        Assert.DoesNotContain("tel:", code.HtmlBody);
    }

    /// <summary>כשאי אפשר לקרוא את פרטי החנות, המייל ללקוח בכל זאת נשלח, עם הקישור לאתר בלבד.</summary>
    [Fact]
    public async Task Process_StoreDetailsUnavailable_StillSends()
    {
        var sender = new CapturingSender();
        var id = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["url"] = "https://shop.test/reset-77" },
            EmailTemplateNames.PasswordReset);

        await RunProcessorAsync(sender, siteInfoFails: true);

        Assert.Equal(EmailStatus.Sent, (await LoadAsync(id)).Status);
        var reset = Assert.Single(sender.Sent, m => m.HtmlBody.Contains("reset-77"));
        Assert.DoesNotContain("tel:", reset.HtmlBody);
        Assert.Contains(">shop.test</a>", reset.HtmlBody);
    }

    /// <summary>כישלון ראשון: נשאר Pending עם ניסיון נוסף מאוחר יותר, והשגיאה נשמרת.</summary>
    [Fact]
    public async Task Process_Failure_SchedulesRetry()
    {
        var id = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "654321" });

        await RunProcessorAsync(new FailingSender());

        var message = await LoadAsync(id);
        Assert.Equal(EmailStatus.Pending, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.True(message.NextAttemptAt > DateTime.UtcNow);
        Assert.Contains("SMTP down", message.LastError);
    }

    /// <summary>אחרי הניסיון החמישי המייל מסומן Failed, והנתונים נמחקים.</summary>
    [Fact]
    public async Task Process_FailureAtMaxAttempts_MarksFailed()
    {
        var id = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "111111" });
        await using (var db = fixture.CreateDbContext())
        {
            var message = await db.EmailOutbox.SingleAsync(m => m.Id == id);
            message.Attempts = EmailOutboxProcessor.MaxAttempts - 1;
            await db.SaveChangesAsync();
        }

        await RunProcessorAsync(new FailingSender());

        var result = await LoadAsync(id);
        Assert.Equal(EmailStatus.Failed, result.Status);
        Assert.Equal("{}", result.PayloadJson);
    }

    /// <summary>קוד אימות שחיכה יותר מ-10 דקות לא נשלח: מסומן Expired והקוד נמחק.</summary>
    [Fact]
    public async Task Process_ExpiredCode_MarksExpiredWithoutSending()
    {
        var sender = new CapturingSender();
        var id = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "222222" });
        await SetCreatedAtAsync(id, DateTime.UtcNow.AddMinutes(-11));

        await RunProcessorAsync(sender);

        var message = await LoadAsync(id);
        Assert.Equal(EmailStatus.Expired, message.Status);
        Assert.Equal("{}", message.PayloadJson);
        Assert.DoesNotContain(sender.Sent, m => m.HtmlBody.Contains("222222"));
    }

    /// <summary>בלי שולח מוגדר, מייל בתוקף נשאר בתור כמו שהוא, וקוד שפג תוקפו נמחק.</summary>
    [Fact]
    public async Task Process_NoSender_KeepsValidAndExpiresOld()
    {
        var fresh = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "333333" });
        var old = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "444444" });
        await SetCreatedAtAsync(old, DateTime.UtcNow.AddMinutes(-11));

        await RunProcessorAsync(sender: null);

        var freshMessage = await LoadAsync(fresh);
        Assert.Equal(EmailStatus.Pending, freshMessage.Status);
        Assert.Contains("333333", freshMessage.PayloadJson);
        Assert.Equal(EmailStatus.Expired, (await LoadAsync(old)).Status);
    }

    /// <summary>שרת שנעצר באמצע סבב: המייל שכבר יצא נשמר כ-Sent (לא יישלח שוב), והבא נשאר בתור.</summary>
    [Fact]
    public async Task Process_StoppedMidBatch_KeepsWhatWasSent()
    {
        var first = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "111222" });
        var second = await EnqueueAsync(new Dictionary<string, string> { ["name"] = "דנה", ["code"] = "333444" });
        var sender = new StopsOnSecondSender();

        await Assert.ThrowsAsync<OperationCanceledException>(() => RunProcessorAsync(sender));

        var statuses = new[] { (await LoadAsync(first)).Status, (await LoadAsync(second)).Status };
        Assert.Equal(2, sender.Calls);
        Assert.Contains(EmailStatus.Sent, statuses);
        Assert.Contains(EmailStatus.Pending, statuses);
    }

    /// <summary>מכניס מייל קוד אימות לתור עם כתובת ייחודית ומחזיר את המזהה שלו.</summary>
    private async Task<long> EnqueueAsync(Dictionary<string, string> data, string template = EmailTemplateNames.TwoFactorCode)
    {
        var to = $"outbox-{Guid.NewGuid():N}@example.com";
        await using var db = fixture.CreateDbContext();
        await new EmailOutbox(new EmailOutboxRepository(db)).EnqueueAsync(to, template, data, CancellationToken.None);
        var id = await db.EmailOutbox.Where(m => m.To == to).Select(m => m.Id).SingleAsync();
        _enqueued.Add(id);
        return id;
    }

    /// <summary>
    /// מריץ סבב אחד של שליחה עם השולח שהבדיקה בחרה (null = אין שולח מוגדר, כמו ב-Production כרגע). מיילים אחרים
    /// שממתינים בתור המשותף (מבדיקות אחרות) נדחים קודם ליום אחר, כדי שהסבב (עד 20 מיילים) יגיע למיילים של הבדיקה.
    /// </summary>
    private async Task RunProcessorAsync(IEmailSender? sender, bool siteInfoFails = false)
    {
        await using var db = fixture.CreateDbContext();
        await db.EmailOutbox
            .Where(m => m.Status == EmailStatus.Pending && !_enqueued.Contains(m.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.NextAttemptAt, DateTime.UtcNow.AddDays(1)));
        var processor = new EmailOutboxProcessor(new EmailOutboxRepository(db), new SiteInfoOnly(siteInfoFails),
            Options.Create(new StoreOptions { Name = "חנות בדיקה", PublicBaseUrl = "https://shop.test" }),
            NullLogger<EmailOutboxProcessor>.Instance, sender);
        await processor.ProcessDueAsync(CancellationToken.None);
    }

    /// <summary>מעדכן את זמן היצירה של מייל, כדי לדמות מייל שחיכה בתור.</summary>
    private async Task SetCreatedAtAsync(long id, DateTime createdAt)
    {
        await using var db = fixture.CreateDbContext();
        var message = await db.EmailOutbox.SingleAsync(m => m.Id == id);
        message.CreatedAt = createdAt;
        await db.SaveChangesAsync();
    }

    /// <summary>טוען את המייל מהמסד כפי שהוא אחרי העיבוד.</summary>
    private async Task<EmailOutboxMessage> LoadAsync(long id)
    {
        await using var db = fixture.CreateDbContext();
        return await db.EmailOutbox.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    /// <summary>שולח שאוסף את המיילים במקום לשלוח.</summary>
    private sealed class CapturingSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        /// <summary>שומר את המייל ברשימה.</summary>
        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    /// <summary>שולח ששולח את המייל הראשון, ובשני השרת נעצר (הביטול נזרק).</summary>
    private sealed class StopsOnSecondSender : IEmailSender
    {
        public int Calls { get; private set; }

        /// <summary>מצליח בפעם הראשונה, ובשנייה זורק ביטול כמו כיבוי של השרת.</summary>
        public Task SendAsync(EmailMessage message, CancellationToken ct) =>
            ++Calls == 1 ? Task.CompletedTask : throw new OperationCanceledException();
    }

    /// <summary>שולח שתמיד נכשל, כמו שרת מיילים שלא זמין.</summary>
    private sealed class FailingSender : IEmailSender
    {
        /// <summary>זורק חריגה.</summary>
        public Task SendAsync(EmailMessage message, CancellationToken ct) =>
            throw new InvalidOperationException("SMTP down");
    }

    /// <summary>פרטי האתר בלבד, למעבד המיילים (שאר הקריאות לא נדרשות כאן).</summary>
    private sealed class SiteInfoOnly(bool fails) : Store.BL.Services.Content.IContentQueryService
    {
        /// <summary>פרטי חנות קבועים לבדיקה, או כישלון (כמו מסד שלא זמין).</summary>
        public Task<Store.BL.Dtos.Content.SiteInfoDto> GetSiteInfoAsync(CancellationToken ct) =>
            fails
                ? throw new InvalidOperationException("database down")
                : Task.FromResult(new Store.BL.Dtos.Content.SiteInfoDto("חנות בדיקה", "הרצל 1", "03-1234567", "", [], [], []));

        /// <summary>לא בשימוש.</summary>
        public Task<IReadOnlyList<Store.BL.Dtos.Content.BannerDto>> GetBannersAsync(CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<Store.BL.Dtos.Content.ContentPageDto?> GetPageAsync(string slug, CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<Store.BL.Dtos.Content.StoreDetailsDto> GetStoreDetailsAsync(CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<Store.BL.Dtos.Content.TopBarDto> GetTopBarAsync(CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<IReadOnlyList<Store.BL.Dtos.Content.AdminBannerDto>> ListBannersAsync(CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<Store.BL.Dtos.Content.AdminBannerDto?> GetBannerAsync(int id, CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<IReadOnlyList<Store.BL.Dtos.Content.AdminContentPageSummaryDto>> ListPagesAsync(CancellationToken ct) => throw new NotSupportedException();

        /// <summary>לא בשימוש.</summary>
        public Task<Store.BL.Dtos.Content.AdminContentPageDto?> GetAdminPageAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
    }
}
