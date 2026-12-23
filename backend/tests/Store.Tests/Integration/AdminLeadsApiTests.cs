using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Leads;
using Store.DAL.Entities;

namespace Store.Tests.Integration;

/// <summary>
/// ניהול הפניות (F31, D66) מול API ומסד אמיתיים: רשימה עם סינון וחיפוש, פנייה מלאה, עדכון עם היסטוריה, 409 ומחיקה.
/// כל בדיקה יוצרת פניות עם שם ייחודי ומוצאת אותן לפיו.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminLeadsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>דפדפן מנהלת ותגית ייחודית לשמות.</summary>
    public async Task InitializeAsync()
    {
        _admin = await fixture.CreateAdminClientAsync();
        _tag = "L" + Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>שומרת פנייה ישירות במסד, עם שורת היסטוריה ראשונה כמו מהאתר.</summary>
    private async Task<int> AddLeadAsync(string name, LeadType type = LeadType.Question, string phone = "0501234567",
        bool spam = false, DateTime? createdAt = null, string? options = null)
    {
        await using var db = fixture.CreateDbContext();
        var at = createdAt ?? DateTime.UtcNow;
        var lead = new Lead
        {
            Type = type,
            Name = name,
            Phone = phone,
            Email = "c@example.com",
            Message = new string('א', 150),
            City = type == LeadType.Quote ? "חיפה" : null,
            DesiredDimensions = type == LeadType.Quote ? "200x90" : null,
            OptionsSnapshot = options,
            ConsentAt = at,
            Status = LeadStatus.New,
            IsSpam = spam,
            StatusHistory = [new LeadStatusHistory { NewStatus = LeadStatus.New, ChangedAt = at, ChangedBy = "website" }],
        };
        db.Leads.Add(lead);
        await db.SaveChangesAsync();
        if (createdAt is { } created)
        {
            await db.Leads.Where(l => l.Id == lead.Id).ExecuteUpdateAsync(s => s.SetProperty(l => l.CreatedAt, created));
        }

        return lead.Id;
    }

    /// <summary>הרשימה לפי שאילתה, רק הפניות של הבדיקה הזו.</summary>
    private async Task<PagedResult<AdminLeadListItemDto>> ListAsync(string query) =>
        (await _admin.GetFromJsonAsync<PagedResult<AdminLeadListItemDto>>($"/api/admin/leads?pageSize=100&{query}"))!;

    /// <summary>פנייה מלאה.</summary>
    private async Task<AdminLeadDto> GetAsync(int id) =>
        (await _admin.GetFromJsonAsync<AdminLeadDto>($"/api/admin/leads/{id}"))!;

    /// <summary>הרשימה החדשות קודם, עם סינון לפי סטטוס, סוג וספאם, וחיפוש בחלק מהשם.</summary>
    [Fact]
    public async Task List_FiltersAndSearchesByName()
    {
        var older = await AddLeadAsync($"דנה {_tag}", LeadType.Quote, createdAt: DateTime.UtcNow.AddDays(-2));
        var newer = await AddLeadAsync($"רות {_tag}", LeadType.Question, spam: true);

        var all = await ListAsync($"q={_tag}");
        Assert.Equal([newer, older], all.Items.Select(l => l.Id));
        var quote = all.Items.Single(l => l.Id == older);
        Assert.Equal(("Quote", "New", "חיפה", false, 120, "c@example.com"),
            (quote.Type, quote.Status, quote.City, quote.IsSpam, quote.MessageStart!.Length, quote.Email));
        Assert.True(all.Items.Single(l => l.Id == newer).IsSpam);

        Assert.Equal([older], (await ListAsync($"q={_tag}&type=quote")).Items.Select(l => l.Id));
        Assert.Equal([newer], (await ListAsync($"q={_tag}&spam=true")).Items.Select(l => l.Id));
        Assert.Equal(new[] { older, newer }.Order(), (await ListAsync($"q={_tag}&status=new")).Items.Select(l => l.Id).Order());
        Assert.Empty((await ListAsync($"q={_tag}&status=closed")).Items);
    }

    /// <summary>חיפוש בספרות = תחילת הטלפון, גם עם מקפים או קידומת 972+.</summary>
    [Fact]
    public async Task List_SearchesByPhonePrefix()
    {
        var phone = "05" + Random.Shared.Next(10_000_000, 99_999_999);
        var id = await AddLeadAsync($"טל {_tag}", phone: phone);

        Assert.Contains(id, (await ListAsync($"q={phone[..6]}")).Items.Select(l => l.Id));
        Assert.Contains(id, (await ListAsync($"q={Uri.EscapeDataString("+972-" + phone[1..])}")).Items.Select(l => l.Id));
        Assert.Contains(id, (await ListAsync($"q=00972{phone[1..]}")).Items.Select(l => l.Id));
        // The same length, one digit different: not this lead.
        var other = phone[..9] + (phone[9] == '9' ? '0' : (char)(phone[9] + 1));
        Assert.DoesNotContain(id, (await ListAsync($"q={other}")).Items.Select(l => l.Id));
    }

    /// <summary>חיפוש שם בלי תלות באותיות גדולות או קטנות (על השם המנורמל), גם בחלק מהשם.</summary>
    [Fact]
    public async Task List_SearchesNamesIgnoringCase()
    {
        var id = await AddLeadAsync($"Dana Cohen {_tag}");
        Assert.Contains(id, (await ListAsync($"q={Uri.EscapeDataString("cohen " + _tag.ToLowerInvariant())}")).Items.Select(l => l.Id));
    }

    /// <summary>
    /// שתי שמירות במקביל עם אותו RowVersion: אחת מצליחה והשנייה מקבלת 409, ובהיסטוריה נוספת שורה אחת בלבד (שורת
    /// ההיסטוריה של השמירה שנכשלה לא נשמרת).
    /// </summary>
    [Fact]
    public async Task Update_ConcurrentSaves_OneWinsWithOneHistoryRow()
    {
        var id = await AddLeadAsync($"ענבל {_tag}");
        var row = (await GetAsync(id)).RowVersion;
        var second = await fixture.CreateAdminClientAsync();

        var results = await Task.WhenAll(
            _admin.PutAsJsonAsync($"/api/admin/leads/{id}", new UpdateLeadRequest("InProgress", false, null, row)),
            second.PutAsJsonAsync($"/api/admin/leads/{id}", new UpdateLeadRequest("Closed", false, null, row)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.StatusCode).Order());
        await using var db = fixture.CreateDbContext();
        Assert.Equal(2, await db.LeadStatusHistory.CountAsync(h => h.LeadId == id));
    }

    /// <summary>ערכים לא מוכרים = 400.</summary>
    [Fact]
    public async Task List_RejectsUnknownFilters()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/leads?status=done")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/leads?type=sms")).StatusCode);
    }

    /// <summary>פנייה מלאה: פרטי קשר, הבחירות מה-JSON, מועד ההסכמה וההיסטוריה.</summary>
    [Fact]
    public async Task Get_ReturnsTheWholeLead()
    {
        var id = await AddLeadAsync($"מירב {_tag}", LeadType.Quote, options: "{\"צבע\":\"אפור\"}");

        var lead = await GetAsync(id);
        Assert.Equal(("c@example.com", "200x90", "אפור"), (lead.Email, lead.DesiredDimensions, lead.Options["צבע"]));
        var first = Assert.Single(lead.History);
        Assert.Equal((null, "New", "website"), (first.PreviousStatus, first.NewStatus, first.ChangedBy));
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync("/api/admin/leads/999999999")).StatusCode);
    }

    /// <summary>
    /// עדכון: סטטוס חדש נרשם בהיסטוריה עם שם המנהלת, ההערה נשמרת בלי רווחים, וסימון הספאם מתעדכן; אותו סטטוס שוב לא
    /// מוסיף היסטוריה; RowVersion ישן = 409 עם המצב העדכני.
    /// </summary>
    [Fact]
    public async Task Update_RecordsHistoryAndChecksRowVersion()
    {
        var id = await AddLeadAsync($"שירה {_tag}", spam: true);
        var loaded = await GetAsync(id);

        var response = await _admin.PutAsJsonAsync($"/api/admin/leads/{id}",
            new UpdateLeadRequest("inProgress", false, "  חוזרת אחרי החג  ", loaded.RowVersion));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AdminLeadDto>())!;
        Assert.Equal(("InProgress", false, "חוזרת אחרי החג"), (updated.Status, updated.IsSpam, updated.InternalNote));
        var change = updated.History[^1];
        Assert.Equal(("New", "InProgress"), (change.PreviousStatus, change.NewStatus));
        Assert.Equal(ApiFixture.AdminEmail, change.ChangedBy);
        Assert.True((await ListAsync($"q={_tag}")).Items.Single(l => l.Id == id).HasNote);

        var again = await _admin.PutAsJsonAsync($"/api/admin/leads/{id}",
            new UpdateLeadRequest("InProgress", false, "", updated.RowVersion));
        var same = (await again.Content.ReadFromJsonAsync<AdminLeadDto>())!;
        Assert.Equal(2, same.History.Count);
        Assert.Null(same.InternalNote);

        var stale = await _admin.PutAsJsonAsync($"/api/admin/leads/{id}",
            new UpdateLeadRequest("Closed", false, null, loaded.RowVersion));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        Assert.Equal("InProgress", problem.RootElement.GetProperty("current").GetProperty("status").GetString());
        Assert.Equal(2, (await GetAsync(id)).History.Count);
    }

    /// <summary>בקשה לא תקינה = 400: סטטוס לא מוכר, הערה ארוכה מדי, בלי RowVersion.</summary>
    [Fact]
    public async Task Update_RejectsBadInput()
    {
        var id = await AddLeadAsync($"נגה {_tag}");
        var row = (await GetAsync(id)).RowVersion;

        foreach (var request in new[]
                 {
                     new UpdateLeadRequest("Done", false, null, row),
                     new UpdateLeadRequest("1", false, null, row),
                     new UpdateLeadRequest("New,Closed", false, null, row),
                     new UpdateLeadRequest(" 1", false, null, row),
                     new UpdateLeadRequest("New", null, null, row),
                     new UpdateLeadRequest("New", false, new string('x', 2001), row),
                     new UpdateLeadRequest("New", false, null, null),
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PutAsJsonAsync($"/api/admin/leads/{id}", request)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound,
            (await _admin.PutAsJsonAsync("/api/admin/leads/999999999", new UpdateLeadRequest("New", false, null, row))).StatusCode);
    }

    /// <summary>מחיקה עם RowVersion: ישן = 409; עדכני = 204, והפנייה וההיסטוריה שלה נמחקות.</summary>
    [Fact]
    public async Task Delete_RemovesLeadAndHistory()
    {
        var id = await AddLeadAsync($"הדס {_tag}");
        var loaded = await GetAsync(id);
        var updated = (await (await _admin.PutAsJsonAsync($"/api/admin/leads/{id}",
            new UpdateLeadRequest("Closed", false, null, loaded.RowVersion))).Content.ReadFromJsonAsync<AdminLeadDto>())!;

        var stale = await _admin.DeleteAsync($"/api/admin/leads/{id}?rowVersion={Uri.EscapeDataString(loaded.RowVersion)}");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var deleted = await _admin.DeleteAsync($"/api/admin/leads/{id}?rowVersion={Uri.EscapeDataString(updated.RowVersion)}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await using var db = fixture.CreateDbContext();
        Assert.False(await db.Leads.AnyAsync(l => l.Id == id));
        Assert.False(await db.LeadStatusHistory.AnyAsync(h => h.LeadId == id));
    }

    /// <summary>רק למנהלת: בלי התחברות = 401.</summary>
    [Fact]
    public async Task RequiresAdmin()
    {
        var anonymous = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/leads")).StatusCode);
    }
}
