using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Store.BL.Domain;
using Store.BL.Dtos.Content;
using Store.DAL.Entities;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות ניהול התוכן (T-46, F28, D35) מול API ומסד אמיתיים: פרטי החנות, הפס העליון, באנרים מתוזמנים ועמודי תוכן,
/// 409 על שמירה מתחרה, ניקוי ה-Cache של האתר אחרי שמירה, סינון ה-HTML, והרשאות.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class ContentApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private readonly List<AdminBannerDto> _banners = [];
    private HttpClient _admin = null!;
    private HttpClient _public = null!;

    /// <summary>דפדפן מנהלת מחובר, ודפדפן ציבורי.</summary>
    public async Task InitializeAsync()
    {
        _admin = await fixture.CreateAdminClientAsync();
        _public = fixture.Factory.CreateClient();
    }

    /// <summary>מוחק את הבאנרים שהבדיקה יצרה, וסוגר את הדפדפנים.</summary>
    public async Task DisposeAsync()
    {
        foreach (var banner in _banners)
        {
            var current = await _admin.GetFromJsonAsync<AdminBannerDto>($"/api/admin/content/banners/{banner.Id}");
            await _admin.DeleteAsync($"/api/admin/content/banners/{banner.Id}?rowVersion={Uri.EscapeDataString(current!.RowVersion)}");
        }

        _admin.Dispose();
        _public.Dispose();
    }

    /// <summary>ה-RowVersion מתוך תשובת 409 (השדה current).</summary>
    private static async Task<string?> CurrentRowVersionAsync(HttpResponseMessage conflict)
    {
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        var current = problem.RootElement.GetProperty("current");
        return current.TryGetProperty("rowVersion", out var rv) && rv.ValueKind == JsonValueKind.String ? rv.GetString() : null;
    }

    /// <summary>
    /// פרטי החנות: שמירה מופיעה מיד באתר (ה-Cache מתנקה), רווחים ושורות ריקות נמחקים, RowVersion ישן מחזיר 409 עם
    /// המצב העדכני, ושמירה "ראשונה" (בלי RowVersion) כשכבר יש פרטים מחזירה 409.
    /// </summary>
    [Fact]
    public async Task StoreDetails_SaveShowsOnSiteAndDetectsConflicts()
    {
        var before = (await _public.GetFromJsonAsync<SiteInfoDto>("/api/site"))!;
        var loaded = (await _admin.GetFromJsonAsync<StoreDetailsDto>("/api/admin/content/store-details"))!;
        var address = $"רחוב הבדיקה {Guid.NewGuid().ToString("N")[..6]}, ירושלים";

        var response = await _admin.PutAsJsonAsync("/api/admin/content/store-details", new UpdateStoreDetailsRequest(
            $"  {address}  ", "02-1234567", "\nא'-ה' 10:00-20:00  \r\n  ו' 9:00-13:00\n\n",
            ["https://cdn.example.com/showroom-1.jpg", "https://cdn.example.com/showroom-1.jpg"], loaded.RowVersion,
            " shop@example.com "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = (await response.Content.ReadFromJsonAsync<StoreDetailsDto>())!;
        Assert.Equal(address, saved.Address);
        Assert.Equal("א'-ה' 10:00-20:00\nו' 9:00-13:00", saved.OpeningHours);
        Assert.Single(saved.ShowroomImages);
        Assert.False(string.IsNullOrEmpty(saved.UpdatedBy));

        var site = (await _public.GetFromJsonAsync<SiteInfoDto>("/api/site"))!;
        Assert.Equal((address, "02-1234567", "shop@example.com"), (site.Address, site.Phone, site.Email));
        Assert.Equal("shop@example.com", saved.Email);
        Assert.Equal(before.StoreName, site.StoreName);

        var stale = await _admin.PutAsJsonAsync("/api/admin/content/store-details",
            new UpdateStoreDetailsRequest("אחר", null, null, null, loaded.RowVersion ?? "AAAAAAAAAAA="));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(saved.RowVersion, await CurrentRowVersionAsync(stale));

        var firstAgain = await _admin.PutAsJsonAsync("/api/admin/content/store-details",
            new UpdateStoreDetailsRequest("אחר", null, null, null, null));
        Assert.Equal(HttpStatusCode.Conflict, firstAgain.StatusCode);
    }

    /// <summary>טלפון לא תקין, תמונה ב-http, שעות ארוכות מדי ומייל לא תקין (או שני מיילים): 400. מספר כוכבית מותר.</summary>
    [Fact]
    public async Task StoreDetails_InvalidInput_Returns400()
    {
        async Task<HttpStatusCode> PutAsync(UpdateStoreDetailsRequest r) =>
            (await _admin.PutAsJsonAsync("/api/admin/content/store-details", r)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(new("כתובת", "12345", null, null, null)));
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(new(null, null, null, ["http://cdn.example.com/a.jpg"], null)));
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(new(null, null, new string('א', 501), null, null)));
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(new(null, null, null, null, null, "not-an-email")));
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(new(null, null, null, null, null, "a@b.test;c@d.test")));
        Assert.Equal(HttpStatusCode.BadRequest, await PutAsync(new(null, "*1234", null, null, "not-base64")));
    }

    /// <summary>הפס העליון: כמה הודעות לפי הסדר; באתר מופיעות רק הפעילות; קישור javascript ורשימה ארוכה מדי: 400.</summary>
    [Fact]
    public async Task TopBar_ShowsOnlyActiveMessagesInOrder()
    {
        var loaded = (await _admin.GetFromJsonAsync<TopBarDto>("/api/admin/content/top-bar"))!;
        var tag = Guid.NewGuid().ToString("N")[..6];

        var response = await _admin.PutAsJsonAsync("/api/admin/content/top-bar", new UpdateTopBarRequest(
        [
            new($"  הובלה חינם {tag}  ", "/sale", true),
            new($"כבויה {tag}", null, false),
            new($"מבצע {tag}", "https://example.com/sale", true),
        ], loaded.RowVersion));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var site = (await _public.GetFromJsonAsync<SiteInfoDto>("/api/site"))!;
        Assert.Equal([$"הובלה חינם {tag}", $"מבצע {tag}"], site.TopBar.Select(m => m.Text));
        Assert.Equal("/sale", site.TopBar[0].LinkUrl);
        Assert.Equal(3, (await _admin.GetFromJsonAsync<TopBarDto>("/api/admin/content/top-bar"))!.Messages.Count);

        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync("/api/admin/content/top-bar",
            new UpdateTopBarRequest([new("רע", "javascript:alert(1)", true)], null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync("/api/admin/content/top-bar",
            new UpdateTopBarRequest(Enumerable.Range(0, 11).Select(i => new AdminTopBarMessageDto($"הודעה {i}", null, true)).ToList(), null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync("/api/admin/content/top-bar",
            new UpdateTopBarRequest([new("   ", null, true)], null))).StatusCode);
    }

    /// <summary>יוצר באנר דרך ה-API ושומר אותו למחיקה בסוף הבדיקה.</summary>
    private async Task<AdminBannerDto> CreateBannerAsync(string title, DateOnly? startsOn = null, DateOnly? endsOn = null,
        bool isActive = true, int sortOrder = 0)
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/content/banners", new SaveBannerRequest(
            title, "טקסט", "לקנייה", "/category/sofas", "https://cdn.example.com/d.jpg", "https://cdn.example.com/m.jpg",
            startsOn, endsOn, sortOrder, isActive, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var banner = (await response.Content.ReadFromJsonAsync<AdminBannerDto>())!;
        _banners.Add(banner);
        return banner;
    }

    /// <summary>
    /// באתר מוצגים רק באנרים פעילים בתוך התאריכים (כולל יום הסיום), לפי הסדר; בניהול כולם, עם IsLive. עדכון מופיע מיד,
    /// RowVersion ישן מחזיר 409, ומחיקה בלי RowVersion מחזירה 400.
    /// </summary>
    [Fact]
    public async Task Banners_ScheduleOrderUpdateAndDelete()
    {
        var today = IsraelTime.Today();
        var tag = Guid.NewGuid().ToString("N")[..6];
        var second = await CreateBannerAsync($"שני {tag}", sortOrder: 20);
        var first = await CreateBannerAsync($"ראשון {tag}", startsOn: today, endsOn: today, sortOrder: 10);
        var future = await CreateBannerAsync($"עתידי {tag}", startsOn: today.AddDays(1));
        var expired = await CreateBannerAsync($"הסתיים {tag}", endsOn: today.AddDays(-1));
        var off = await CreateBannerAsync($"כבוי {tag}", isActive: false);

        async Task<List<string?>> LiveTitlesAsync() =>
            (await _public.GetFromJsonAsync<List<BannerDto>>("/api/banners"))!
                .Select(b => b.Title).Where(t => t is not null && t.EndsWith(tag, StringComparison.Ordinal)).ToList();

        Assert.Equal([first.Title, second.Title], await LiveTitlesAsync());
        Assert.Equal((today, today), (first.StartsOn, first.EndsOn));
        var admin = (await _admin.GetFromJsonAsync<List<AdminBannerDto>>("/api/admin/content/banners"))!;
        Assert.Equal([true, true, false, false, false],
            new[] { first, second, future, expired, off }.Select(b => admin.Single(a => a.Id == b.Id).IsLive));

        var update = new SaveBannerRequest(second.Title, null, null, null, second.DesktopImageUrl, second.MobileImageUrl,
            null, null, 5, true, second.RowVersion);
        var updated = await _admin.PutAsJsonAsync($"/api/admin/content/banners/{second.Id}", update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal([second.Title, first.Title], await LiveTitlesAsync());

        var stale = await _admin.PutAsJsonAsync($"/api/admin/content/banners/{second.Id}", update);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync($"/api/admin/content/banners/{second.Id}",
            update with { RowVersion = null })).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.DeleteAsync($"/api/admin/content/banners/{first.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _admin.DeleteAsync(
            $"/api/admin/content/banners/{second.Id}?rowVersion={Uri.EscapeDataString(second.RowVersion)}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync(
            $"/api/admin/content/banners/{first.Id}?rowVersion={Uri.EscapeDataString(first.RowVersion)}")).StatusCode);
        _banners.Remove(first);
        Assert.Equal([second.Title], await LiveTitlesAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/content/banners/{first.Id}")).StatusCode);
    }

    /// <summary>בלי תמונות, קישור לא בטוח, כפתור בלי קישור ותאריכים הפוכים: 400.</summary>
    [Fact]
    public async Task Banners_InvalidInput_Returns400()
    {
        var valid = new SaveBannerRequest("כותרת", null, null, null, "https://cdn.example.com/d.jpg",
            "https://cdn.example.com/m.jpg", null, null, 0, true, null);
        var today = IsraelTime.Today();

        foreach (var request in new[]
                 {
                     valid with { DesktopImageUrl = null },
                     valid with { MobileImageUrl = "http://cdn.example.com/m.jpg" },
                     valid with { LinkUrl = "javascript:alert(1)" },
                     valid with { ButtonText = "לחצו" },
                     valid with { StartsOn = today, EndsOn = today.AddDays(-1) },
                     valid with { SortOrder = -1 },
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest,
                (await _admin.PostAsJsonAsync("/api/admin/content/banners", request)).StatusCode);
        }
    }

    /// <summary>
    /// חמשת העמודים קיימים; עמוד ריק לא מוצג באתר (404); אחרי שמירה הוא מוצג עם HTML מסונן, גם ב-Slug באותיות גדולות;
    /// RowVersion ישן מחזיר 409, ו-Slug שאינו מהרשימה 404.
    /// </summary>
    [Fact]
    public async Task Pages_EditSanitizesAndPublishes()
    {
        var pages = (await _admin.GetFromJsonAsync<List<AdminContentPageSummaryDto>>("/api/admin/content/pages"))!;
        Assert.Equal(ContentPageSlugs.All.Select(p => p.Slug), pages.Select(p => p.Slug));

        var loaded = (await _admin.GetFromJsonAsync<AdminContentPageDto>($"/api/admin/content/pages/{ContentPageSlugs.Accessibility}"))!;
        if (loaded.Html.Length == 0)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _public.GetAsync($"/api/pages/{ContentPageSlugs.Accessibility}")).StatusCode);
        }

        var tag = Guid.NewGuid().ToString("N")[..6];
        var response = await _admin.PutAsJsonAsync($"/api/admin/content/pages/{ContentPageSlugs.Accessibility}",
            new UpdateContentPageRequest("  הצהרת נגישות  ", $"<h2 onclick=\"x()\">נגישות {tag}</h2><script>alert(1)</script>",
                "נגישות | החנות", "", loaded.RowVersion));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = (await response.Content.ReadFromJsonAsync<AdminContentPageDto>())!;
        Assert.Equal($"<h2>נגישות {tag}</h2>", saved.Html);
        Assert.Null(saved.SeoDescription);

        var published = (await _public.GetFromJsonAsync<ContentPageDto>("/api/pages/ACCESSIBILITY"))!;
        Assert.Equal(("הצהרת נגישות", $"<h2>נגישות {tag}</h2>", "נגישות | החנות"),
            (published.Title, published.Html, published.SeoTitle));

        var stale = await _admin.PutAsJsonAsync($"/api/admin/content/pages/{ContentPageSlugs.Accessibility}",
            new UpdateContentPageRequest("כותרת", "<p>אחר</p>", null, null, loaded.RowVersion));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(saved.RowVersion, await CurrentRowVersionAsync(stale));

        // העמוד כבר ב-Cache: שמירה חדשה מופיעה מיד, ועמוד שהתרוקן (רק תגיות ריקות) יורד מהאתר.
        var resaved = (await (await _admin.PutAsJsonAsync($"/api/admin/content/pages/{ContentPageSlugs.Accessibility}",
            new UpdateContentPageRequest("הצהרת נגישות", $"<p>חדש {tag}</p>", null, null, saved.RowVersion)))
            .Content.ReadFromJsonAsync<AdminContentPageDto>())!;
        Assert.Equal($"<p>חדש {tag}</p>", (await _public.GetFromJsonAsync<ContentPageDto>($"/api/pages/{ContentPageSlugs.Accessibility}"))!.Html);
        // A page with content is linked from the site (D73), with the title the owner set.
        Assert.Contains(new ContentPageLinkDto(ContentPageSlugs.Accessibility, "הצהרת נגישות"),
            (await _public.GetFromJsonAsync<SiteInfoDto>("/api/site"))!.Pages);
        var emptied = await _admin.PutAsJsonAsync($"/api/admin/content/pages/{ContentPageSlugs.Accessibility}",
            new UpdateContentPageRequest("הצהרת נגישות", "<p></p>", null, null, resaved.RowVersion));
        Assert.Equal(HttpStatusCode.OK, emptied.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _public.GetAsync($"/api/pages/{ContentPageSlugs.Accessibility}")).StatusCode);
        // An emptied page is no longer linked (D73).
        Assert.DoesNotContain((await _public.GetFromJsonAsync<SiteInfoDto>("/api/site"))!.Pages,
            p => p.Slug == ContentPageSlugs.Accessibility);

        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PutAsJsonAsync("/api/admin/content/pages/blog",
            new UpdateContentPageRequest("בלוג", "<p>x</p>", null, null, saved.RowVersion))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _public.GetAsync("/api/pages/blog")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync($"/api/admin/content/pages/{ContentPageSlugs.Accessibility}",
            new UpdateContentPageRequest(" ", "<p>x</p>", null, null, saved.RowVersion))).StatusCode);
    }

    /// <summary>אורח מקבל 401 ולקוח 403 בממשק התוכן; ה-API הציבורי פתוח לכולם.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await _public.GetAsync("/api/admin/content/store-details")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/content/banners")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PutAsJsonAsync("/api/admin/content/top-bar",
            new UpdateTopBarRequest([], null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _public.GetAsync("/api/site")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _public.GetAsync("/api/banners")).StatusCode);
    }
}
