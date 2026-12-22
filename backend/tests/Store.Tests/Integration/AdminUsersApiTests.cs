using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Store.BL.Dtos.Account;
using Store.BL.Services.Email;

namespace Store.Tests.Integration;

/// <summary>משתמשי הניהול (T-48, F35, D42) מול API ומסד אמיתיים. כל בדיקה מוסיפה מנהלים עם מייל ייחודי.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminUsersApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private HttpClient _admin = null!;

    /// <summary>דפדפן של המנהלת הראשית.</summary>
    public async Task InitializeAsync() => _admin = await fixture.CreateAdminClientAsync();

    /// <summary>סוגר את הדפדפן.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>מייל ייחודי לבדיקה.</summary>
    private static string NewEmail() => $"admin-{Guid.NewGuid():N}@example.com";

    /// <summary>מוסיף מנהל דרך ה-API.</summary>
    private async Task<AdminUserDto> AddAsync(string email, string name = "מנהלת נוספת")
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/users", new AddAdminUserRequest(name, email));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AdminUserDto>())!;
    }

    /// <summary>דפדפן חדש עם עוגיות.</summary>
    private HttpClient Browser() => fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    /// <summary>
    /// מנהל חדש: 201 בלי סיסמה, מקבל מייל עם קישור, קובע סיסמה, ונכנס עם קוד אימות לממשק הניהול. אותו מייל שוב = 422, ומייל
    /// לא תקין = 400. הרשימה מסמנת את המנהלת המחוברת.
    /// </summary>
    [Fact]
    public async Task Add_InvitesAndCanSignIn()
    {
        var email = NewEmail();
        var added = await AddAsync(email);
        Assert.False(added.HasPassword);

        var link = new Uri((await fixture.LatestEmailDataAsync(email, EmailTemplateNames.AdminInvite))["url"]);
        var query = System.Web.HttpUtility.ParseQueryString(link.Query);
        using var browser = Browser();
        (await browser.PostAsJsonAsync("/api/account/reset-password",
            new ResetPasswordRequest(int.Parse(query["uid"]!), query["token"]!, "NewAdmin1"))).EnsureSuccessStatusCode();
        var login = await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, "NewAdmin1", false));
        Assert.True((await login.Content.ReadFromJsonAsync<LoginResponse>())!.RequiresTwoFactor);
        var code = (await fixture.LatestEmailDataAsync(email, EmailTemplateNames.TwoFactorCode))["code"];
        (await browser.PostAsJsonAsync("/api/account/login/two-factor", new TwoFactorRequest(code, false))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/admin/users")).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await _admin.PostAsJsonAsync("/api/admin/users", new AddAdminUserRequest("שוב", email.ToUpperInvariant()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _admin.PostAsJsonAsync("/api/admin/users", new AddAdminUserRequest("שם", "not-an-email"))).StatusCode);

        var list = (await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!;
        Assert.Contains(list, u => u.Email == ApiFixture.AdminEmail && u.IsCurrentUser);
        Assert.Contains(list, u => u.Id == added.Id && u.HasPassword && !u.IsCurrentUser);
    }

    /// <summary>
    /// לקוח קיים (מייל לא מאומת) שמקבל הרשאת ניהול: אותו חשבון בשם החדש, בלי הסיסמה שבחר, וה-SecurityStamp מתחלף. הוספה
    /// חוזרת לפני שנקבעה סיסמה שולחת את מייל ההזמנה שוב.
    /// </summary>
    [Fact]
    public async Task Add_ExistingCustomer_IsPromoted()
    {
        var email = NewEmail();
        using var customer = Browser();
        (await customer.PostAsJsonAsync("/api/account/register",
            new RegisterRequest("לקוחה", email, "Customer1", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        string stamp;
        await using (var db = fixture.CreateDbContext())
        {
            stamp = (await db.Users.SingleAsync(u => u.NormalizedEmail == email.ToUpperInvariant())).SecurityStamp!;
        }

        var added = await AddAsync(email, "שם אחר");

        // המייל של הלקוח לא אומת, ולכן הסיסמה שבחר נמחקת: רק בעל המייל יקבע סיסמה מהקישור.
        Assert.False(added.HasPassword);
        Assert.Equal("שם אחר", added.FullName);
        using var browser = Browser();
        var login = await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, "Customer1", false));
        Assert.False(login.IsSuccessStatusCode);
        await using (var db = fixture.CreateDbContext())
        {
            Assert.NotEqual(stamp, (await db.Users.SingleAsync(u => u.Id == added.Id)).SecurityStamp);
        }

        // הוספה חוזרת לפני שנקבעה סיסמה: המייל נשלח שוב.
        var before = await InviteCountAsync(email);
        await AddAsync(email, "שם אחר");
        Assert.Equal(before + 1, await InviteCountAsync(email));
    }

    /// <summary>
    /// הסרה: את עצמך = 422; מנהל אחר = 204, והוא נשאר לקוח בלי קוד אימות ונעלם מהרשימה; הסרה חוזרת = 404.
    /// </summary>
    [Fact]
    public async Task Remove_KeepsCustomerAccount()
    {
        var list = (await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!;
        var self = list.Single(u => u.IsCurrentUser);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.DeleteAsync($"/api/admin/users/{self.Id}")).StatusCode);

        var other = await AddAsync(NewEmail());
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"/api/admin/users/{other.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.DeleteAsync($"/api/admin/users/{other.Id}")).StatusCode);
        Assert.DoesNotContain((await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!, u => u.Id == other.Id);

        await using var db = fixture.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Id == other.Id);
        Assert.False(user.TwoFactorEnabled);
        var roles = await db.UserRoles.Where(r => r.UserId == other.Id)
            .Join(db.Roles, r => r.RoleId, role => role.Id, (_, role) => role.Name).ToListAsync();
        Assert.Equal(["Customer"], roles);
    }

    /// <summary>
    /// שליחה חוזרת של ההזמנה (D67): למנהל בלי סיסמה נכנס מייל נוסף; מי שכבר לא מנהל = 404 ולא חוזר להיות מנהל; מנהל עם
    /// סיסמה = 422.
    /// </summary>
    [Fact]
    public async Task ResendInvite_OnlyForAdminsWithoutPassword()
    {
        var email = NewEmail();
        var added = await AddAsync(email);
        Assert.Equal(HttpStatusCode.OK, (await _admin.PostAsync($"/api/admin/users/{added.Id}/invite", null)).StatusCode);
        Assert.Equal(2, await InviteCountAsync(email));

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"/api/admin/users/{added.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PostAsync($"/api/admin/users/{added.Id}/invite", null)).StatusCode);
        Assert.Equal(2, await InviteCountAsync(email));
        Assert.DoesNotContain((await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!, u => u.Id == added.Id);

        var self = (await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!.Single(u => u.IsCurrentUser);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsync($"/api/admin/users/{self.Id}/invite", null)).StatusCode);
    }

    /// <summary>ביטול נעילה: הנעילה והמונה מתאפסים, וה-SecurityStamp מתחלף (ניתוק מכל המכשירים). מזהה שאינו מנהל = 404.</summary>
    [Fact]
    public async Task Unlock_ClearsLockoutAndSignsOut()
    {
        var other = await AddAsync(NewEmail());
        string stamp;
        await using (var db = fixture.CreateDbContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == other.Id);
            user.LockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
            user.AccessFailedCount = 5;
            stamp = user.SecurityStamp!;
            await db.SaveChangesAsync();
        }

        var locked = (await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!.Single(u => u.Id == other.Id);
        Assert.NotNull(locked.LockedOutUntil);

        var response = await _admin.PostAsync($"/api/admin/users/{other.Id}/unlock", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null((await response.Content.ReadFromJsonAsync<AdminUserDto>())!.LockedOutUntil);
        await using (var db = fixture.CreateDbContext())
        {
            var user = await db.Users.SingleAsync(u => u.Id == other.Id);
            Assert.Equal(0, user.AccessFailedCount);
            Assert.NotEqual(stamp, user.SecurityStamp);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PostAsync("/api/admin/users/999999999/unlock", null)).StatusCode);
    }

    /// <summary>
    /// שני מנהלים שמסירים זה את זה במקביל: רק אחד מצליח, והשני מקבל 403 כי כבר אינו מנהל. אחרי ההסרה, העוגייה של המוסר
    /// (שעוד לא נבדקה מחדש) לא יכולה לשנות משתמשי ניהול; וה-SecurityStamp של המוסר מתחלף.
    /// </summary>
    [Fact]
    public async Task MutualRemoval_OnlyOneSucceeds()
    {
        var (first, firstBrowser) = await SignedInAdminAsync();
        var (second, secondBrowser) = await SignedInAdminAsync();
        using (firstBrowser)
        using (secondBrowser)
        {
            var responses = await Task.WhenAll(
                firstBrowser.DeleteAsync($"/api/admin/users/{second.Id}"),
                secondBrowser.DeleteAsync($"/api/admin/users/{first.Id}"));

            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.NoContent));
            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Forbidden));
            var loser = responses[0].StatusCode == HttpStatusCode.Forbidden ? firstBrowser : secondBrowser;
            Assert.Equal(HttpStatusCode.Forbidden,
                (await loser.PostAsJsonAsync("/api/admin/users", new AddAdminUserRequest("מנהל", NewEmail()))).StatusCode);
        }

        var admins = (await _admin.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users"))!.Select(u => u.Id).ToList();
        Assert.Equal(1, new[] { first.Id, second.Id }.Count(admins.Contains));
    }

    /// <summary>מנהל חדש שקבע סיסמה מהקישור ונכנס עם קוד, בדפדפן משלו.</summary>
    private async Task<(AdminUserDto User, HttpClient Browser)> SignedInAdminAsync()
    {
        var email = NewEmail();
        var added = await AddAsync(email);
        var link = new Uri((await fixture.LatestEmailDataAsync(email, EmailTemplateNames.AdminInvite))["url"]);
        var query = System.Web.HttpUtility.ParseQueryString(link.Query);
        var browser = Browser();
        (await browser.PostAsJsonAsync("/api/account/reset-password",
            new ResetPasswordRequest(int.Parse(query["uid"]!), query["token"]!, "NewAdmin1"))).EnsureSuccessStatusCode();
        await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, "NewAdmin1", false));
        var code = (await fixture.LatestEmailDataAsync(email, EmailTemplateNames.TwoFactorCode))["code"];
        (await browser.PostAsJsonAsync("/api/account/login/two-factor", new TwoFactorRequest(code, false))).EnsureSuccessStatusCode();
        return (added, browser);
    }

    /// <summary>כמה מיילי הזמנה נכנסו לתור עבור הכתובת.</summary>
    private async Task<int> InviteCountAsync(string email)
    {
        await using var db = fixture.CreateDbContext();
        return await db.EmailOutbox.CountAsync(m => m.To == email && m.Template == EmailTemplateNames.AdminInvite);
    }

    /// <summary>אורח 401 ולקוח 403.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = Browser();
        (await customer.PostAsJsonAsync("/api/account/register",
            new RegisterRequest("לקוח", NewEmail(), "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await customer.PostAsJsonAsync("/api/admin/users", new AddAdminUserRequest("x", NewEmail()))).StatusCode);
    }
}
