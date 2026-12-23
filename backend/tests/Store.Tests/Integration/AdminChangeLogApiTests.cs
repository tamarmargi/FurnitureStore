using System.Net;
using System.Net.Http.Json;
using Store.BL.Dtos.Account;
using Store.BL.Dtos.Attributes;
using Store.BL.Dtos.Categories;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Content;
using Store.BL.Dtos.Coupons;
using Store.BL.Services.ChangeLog;

namespace Store.Tests.Integration;

/// <summary>
/// היומן המרכזי של ממשק הניהול (R7, D70) מול API ומסד אמיתיים: כל שינוי נרשם עם מי שינה, שם הפריט ומה היה ומה נהיה,
/// והרשימה מסננת לפי סוג, שם ותאריכים. כל בדיקה עובדת על פריטים עם שם ייחודי.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminChangeLogApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>דפדפן מנהלת ותגית ייחודית.</summary>
    public async Task InitializeAsync()
    {
        _admin = await fixture.CreateAdminClientAsync();
        _tag = Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>סוגר את הדפדפן.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>הרשומות של הסוג והשם, מהחדשה לישנה.</summary>
    private async Task<IReadOnlyList<ChangeLogEntryDto>> LogAsync(string type, string name) =>
        (await _admin.GetFromJsonAsync<PagedResult<ChangeLogEntryDto>>(
            $"/api/admin/change-log?type={type}&q={Uri.EscapeDataString(name)}&pageSize=100"))!.Items;

    /// <summary>הערך הישן והחדש של שדה ברשומה.</summary>
    private static (string? Before, string? After) Field(ChangeLogEntryDto entry, string label)
    {
        var change = Assert.Single(entry.Changes, c => c.Field == label);
        return (change.Before, change.After);
    }

    /// <summary>
    /// קטגוריה: יצירה נרשמת עם כל השדות שמולאו, עדכון רק עם מה שהשתנה, ושמירה בלי שינוי לא נרשמת; מי שינה = המנהלת.
    /// </summary>
    [Fact]
    public async Task Category_CreateAndUpdate_AreLogged()
    {
        var name = $"קטגוריה {_tag}";
        var created = await _admin.PostAsJsonAsync("/api/admin/categories",
            new SaveCategoryRequest(null, name, $"c-{_tag}", null, null, null, true, true, null, null, null, null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var category = (await created.Content.ReadFromJsonAsync<AdminCategoryDto>())!;

        var update = new SaveCategoryRequest(null, name, $"c-{_tag}", null, null, "טקסט חדש", false, true, null, null, null,
            category.RowVersion);
        var updated = (await (await _admin.PutAsJsonAsync($"/api/admin/categories/{category.Id}", update))
            .Content.ReadFromJsonAsync<AdminCategoryDto>())!;
        // The same values again: saved (200), but nothing changed, so nothing logged.
        var same = await _admin.PutAsJsonAsync($"/api/admin/categories/{category.Id}", update with { RowVersion = updated.RowVersion });
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        var sameCategory = (await same.Content.ReadFromJsonAsync<AdminCategoryDto>())!;
        // A stale save is refused (409) and logs nothing either.
        var stale = await _admin.PutAsJsonAsync($"/api/admin/categories/{category.Id}",
            update with { TopText = "ישן", RowVersion = category.RowVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        updated = sameCategory;

        var log = await LogAsync(ChangeLogTypes.Category, name);
        Assert.Equal([ChangeLogActions.Updated, ChangeLogActions.Created], log.Select(e => e.Action));
        Assert.All(log, e => Assert.Equal((category.Id, name, ApiFixture.AdminEmail), (e.EntityId, e.EntityName, e.ChangedBy)));
        Assert.Equal((null, name), Field(log[1], "שם"));
        Assert.Equal(2, log[0].Changes.Count);
        Assert.Equal(("כן", "לא"), Field(log[0], "מוצגת באתר"));
        Assert.Equal((null, "טקסט חדש"), Field(log[0], "טקסט עליון"));

        await _admin.DeleteAsync($"/api/admin/categories/{category.Id}?rowVersion={Uri.EscapeDataString(updated.RowVersion)}");
    }

    /// <summary>
    /// מאפיין בלי קוד נרשם עם הקוד שנוצר; שיוך לקטגוריה של שני מאפיינים באותו שם נשמר ונרשם, והסרת אחד מהם נרשמת
    /// כהסרה (ערך ריק אחרי), בלי שינוי בשאר.
    /// </summary>
    [Fact]
    public async Task Attributes_AndCategoryBindings_AreLogged()
    {
        var name = $"צבע {_tag}";
        async Task<AdminAttributeDto> CreateAttributeAsync() =>
            (await (await _admin.PostAsJsonAsync("/api/admin/attributes",
                    new SaveAttributeRequest(name, null, "Text", null, true, [], null)))
                .Content.ReadFromJsonAsync<AdminAttributeDto>())!;
        var first = await CreateAttributeAsync();
        var second = await CreateAttributeAsync();
        var created = (await LogAsync(ChangeLogTypes.Attribute, name)).Single(e => e.EntityId == first.Id);
        Assert.Equal((null, $"a{first.Id}"), Field(created, "קוד"));

        var category = (await (await _admin.PostAsJsonAsync("/api/admin/categories",
                new SaveCategoryRequest(null, $"קט {_tag}", $"k-{_tag}", null, null, null, true, true, null, null, null, null)))
            .Content.ReadFromJsonAsync<AdminCategoryDto>())!;
        var bindings = (await _admin.GetFromJsonAsync<CategoryAttributesDto>($"/api/admin/categories/{category.Id}/attributes"))!;
        var both = await _admin.PutAsJsonAsync($"/api/admin/categories/{category.Id}/attributes",
            new UpdateCategoryAttributesRequest(
                [new(first.Id, false, false, "Info", true), new(second.Id, false, false, "Info", true)], bindings.RowVersion));
        Assert.Equal(HttpStatusCode.OK, both.StatusCode);
        var afterBoth = (await both.Content.ReadFromJsonAsync<CategoryAttributesDto>())!;
        var one = await _admin.PutAsJsonAsync($"/api/admin/categories/{category.Id}/attributes",
            new UpdateCategoryAttributesRequest([new(first.Id, false, false, "Info", true)], afterBoth.RowVersion));
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);

        var log = await LogAsync(ChangeLogTypes.CategoryAttributes, $"קט {_tag}");
        Assert.Equal(2, log.Count);
        var removal = Assert.Single(log[0].Changes);
        Assert.Equal(($"{name} ({second.Code})", "מידע, במפרט, מקום 2", (string?)null), (removal.Field, removal.Before, removal.After));

        // Leave the shared database as it was: other test classes seed the catalog again.
        var current = (await _admin.GetFromJsonAsync<AdminCategoryDto>($"/api/admin/categories/{category.Id}"))!;
        Assert.Equal(HttpStatusCode.NoContent,
            (await _admin.DeleteAsync($"/api/admin/categories/{category.Id}?rowVersion={Uri.EscapeDataString(current.RowVersion)}")).StatusCode);
        foreach (var id in new[] { first.Id, second.Id })
        {
            var attribute = (await _admin.GetFromJsonAsync<AdminAttributeDto>($"/api/admin/attributes/{id}"))!;
            Assert.Equal(HttpStatusCode.NoContent,
                (await _admin.DeleteAsync($"/api/admin/attributes/{id}?rowVersion={Uri.EscapeDataString(attribute.RowVersion)}")).StatusCode);
        }
    }

    /// <summary>פס עליון ועמוד תוכן: ההודעה שנוספה, והתוכן שהשתנה מסומן בלי הטקסט עצמו.</summary>
    [Fact]
    public async Task TopBarAndPage_AreLogged()
    {
        var bar = (await _admin.GetFromJsonAsync<TopBarDto>("/api/admin/content/top-bar"))!;
        var text = $"מבצע {_tag}";
        var messages = bar.Messages.Append(new AdminTopBarMessageDto(text, null, false)).ToList();
        var savedBar = (await (await _admin.PutAsJsonAsync("/api/admin/content/top-bar", new UpdateTopBarRequest(messages, bar.RowVersion)))
            .Content.ReadFromJsonAsync<TopBarDto>())!;
        var barEntry = (await LogAsync(ChangeLogTypes.TopBar, "פס עליון"))[0];
        Assert.Equal((null, $"{text} (מוסתרת)"), Field(barEntry, $"הודעה {messages.Count}"));
        await _admin.PutAsJsonAsync("/api/admin/content/top-bar", new UpdateTopBarRequest(bar.Messages, savedBar.RowVersion));

        var page = (await _admin.GetFromJsonAsync<AdminContentPageDto>("/api/admin/content/pages/about"))!;
        var html = $"<p>{_tag}</p>";
        var savedPage = await _admin.PutAsJsonAsync("/api/admin/content/pages/about",
            new UpdateContentPageRequest(page.Title, html, page.SeoTitle, page.SeoDescription, page.RowVersion));
        Assert.Equal(HttpStatusCode.OK, savedPage.StatusCode);
        var pageEntry = (await LogAsync(ChangeLogTypes.ContentPage, page.Title))[0];
        Assert.Equal("גרסה חדשה", Field(pageEntry, "התוכן").After);
        Assert.DoesNotContain(pageEntry.Changes, c => (c.After ?? "").Contains(_tag));
    }

    /// <summary>קופון: יצירה, עדכון אחוז, ומחיקה עם הערכים שהיו.</summary>
    [Fact]
    public async Task Coupon_Lifecycle_IsLogged()
    {
        var code = $"LOG-{_tag}".ToUpperInvariant();
        var created = (await (await _admin.PostAsJsonAsync("/api/admin/coupons",
                new SaveCouponRequest(code, "Percent", 10, null, null, null, null, null, true, null)))
            .Content.ReadFromJsonAsync<AdminCouponDto>())!;
        var updated = (await (await _admin.PutAsJsonAsync($"/api/admin/coupons/{created.Id}",
                new SaveCouponRequest(code, "Percent", 15, null, null, null, null, null, true, created.RowVersion)))
            .Content.ReadFromJsonAsync<AdminCouponDto>())!;
        var deleted = await _admin.DeleteAsync($"/api/admin/coupons/{created.Id}?rowVersion={Uri.EscapeDataString(updated.RowVersion)}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        // The search ignores upper and lower case.
        var log = await LogAsync(ChangeLogTypes.Coupon, code.ToLowerInvariant());
        Assert.Equal([ChangeLogActions.Deleted, ChangeLogActions.Updated, ChangeLogActions.Created], log.Select(e => e.Action));
        Assert.All(log, e => Assert.True(e.ItemDeleted));
        Assert.Equal(("10", "15"), Field(log[1], "ערך"));
        Assert.Equal(("15", null), Field(log[0], "ערך"));
        Assert.Equal(("כל החנות", null), Field(log[0], "חל על"));
    }

    /// <summary>פרטי החנות ובאנר: מה השתנה נרשם, ובבאנר שנמחק גם השם שלו.</summary>
    [Fact]
    public async Task Content_IsLogged()
    {
        var details = (await _admin.GetFromJsonAsync<StoreDetailsDto>("/api/admin/content/store-details"))!;
        var phone = $"03-{Random.Shared.Next(1000000, 9999999)}";
        var saved = await _admin.PutAsJsonAsync("/api/admin/content/store-details",
            new UpdateStoreDetailsRequest(details.Address, phone, details.OpeningHours, details.ShowroomImages, details.RowVersion));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var detailsLog = await LogAsync(ChangeLogTypes.StoreDetails, "פרטי החנות");
        Assert.Contains(detailsLog, e => e.Changes.Any(c => c.Field == "טלפון" && c.After == phone));

        var title = $"באנר {_tag}";
        var banner = (await (await _admin.PostAsJsonAsync("/api/admin/content/banners",
                new SaveBannerRequest(title, null, null, null, "/d.webp", "/m.webp", null, null, 0, true, null)))
            .Content.ReadFromJsonAsync<AdminBannerDto>())!;
        await _admin.DeleteAsync($"/api/admin/content/banners/{banner.Id}?rowVersion={Uri.EscapeDataString(banner.RowVersion)}");

        var bannerLog = await LogAsync(ChangeLogTypes.Banner, title);
        Assert.Equal([ChangeLogActions.Deleted, ChangeLogActions.Created], bannerLog.Select(e => e.Action));
        Assert.Equal(("/d.webp", null), Field(bannerLog[0], "תמונה למחשב"));
    }

    /// <summary>הוספת מנהל נרשמת עם השם והמייל.</summary>
    [Fact]
    public async Task AdminInvite_IsLogged()
    {
        var name = $"מנהלת {_tag}";
        var email = $"log-{_tag}@example.com";
        var added = (await (await _admin.PostAsJsonAsync("/api/admin/users", new AddAdminUserRequest(name, email)))
            .Content.ReadFromJsonAsync<AdminUserDto>())!;

        var entry = Assert.Single(await LogAsync(ChangeLogTypes.AdminUser, name));
        Assert.Equal((added.Id, ChangeLogActions.Invited), (entry.EntityId, entry.Action));
        Assert.Equal((null, email), Field(entry, "מייל"));
        await _admin.DeleteAsync($"/api/admin/users/{added.Id}");
        Assert.Equal(ChangeLogActions.Removed, (await LogAsync(ChangeLogTypes.AdminUser, name))[0].Action);
    }

    /// <summary>סינון לפי תאריכים (שעון ישראל), וקלט לא תקין = 400.</summary>
    [Fact]
    public async Task Filters()
    {
        var code = $"DATE-{_tag}".ToUpperInvariant();
        await _admin.PostAsJsonAsync("/api/admin/coupons", new SaveCouponRequest(code, "Percent", 5, null, null, null, null, null, true, null));
        var today = Store.BL.Domain.IsraelTime.Today();

        var inRange = await _admin.GetFromJsonAsync<PagedResult<ChangeLogEntryDto>>(
            $"/api/admin/change-log?q={code}&from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}");
        Assert.Single(inRange!.Items);
        var before = await _admin.GetFromJsonAsync<PagedResult<ChangeLogEntryDto>>(
            $"/api/admin/change-log?q={code}&to={today.AddDays(-1):yyyy-MM-dd}");
        Assert.Empty(before!.Items);

        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/change-log?type=Nope")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _admin.GetAsync($"/api/admin/change-log?from={today:yyyy-MM-dd}&to={today.AddDays(-1):yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/change-log?to=9999-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Factory.CreateClient().GetAsync("/api/admin/change-log")).StatusCode);
    }
}
