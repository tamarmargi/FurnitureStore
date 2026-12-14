using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Store.BL.Dtos.Account;
using Store.BL.Services.Email;

namespace Store.Tests.Integration;

/// <summary>בדיקות ההרשמה, ההתחברות, קוד האימות של המנהלת ואיפוס הסיסמה, מול API ומסד אמיתיים.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AccountApiTests(ApiFixture fixture)
{
    private const string Password = "Secret123";

    /// <summary>לקוח HTTP חדש עם עוגיות משלו, כמו דפדפן נפרד.</summary>
    private HttpClient NewBrowser() =>
        fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });

    /// <summary>מייל ייחודי לכל בדיקה, כדי שהבדיקות לא ישפיעו זו על זו.</summary>
    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.com";

    /// <summary>הרשמה מחברת את הלקוח, ו-me מחזיר אותו בלי הרשאת ניהול.</summary>
    [Fact]
    public async Task Register_SignsInAndMeReturnsUser()
    {
        using var browser = NewBrowser();
        var email = UniqueEmail();

        var register = await browser.PostAsJsonAsync("/api/account/register",
            new RegisterRequest("ישראל ישראלי", email, Password, "050-123-4567"));
        var me = await browser.GetFromJsonAsync<CurrentUserDto>("/api/account/me");

        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.NotNull(me);
        Assert.Equal(email, me.Email);
        Assert.Equal("0501234567", me.Phone);
        Assert.False(me.IsAdmin);
    }

    /// <summary>מייל שכבר רשום מחזיר 409.</summary>
    [Fact]
    public async Task Register_DuplicateEmail_Returns409()
    {
        using var browser = NewBrowser();
        var email = UniqueEmail();
        await browser.PostAsJsonAsync("/api/account/register", new RegisterRequest("א", email, Password, null));

        var second = await NewBrowser().PostAsJsonAsync("/api/account/register",
            new RegisterRequest("ב", email.ToUpperInvariant(), Password, null));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    /// <summary>סיסמה חלשה מחזירה 400 עם שגיאה בשדה הסיסמה.</summary>
    [Fact]
    public async Task Register_WeakPassword_Returns400()
    {
        var response = await NewBrowser().PostAsJsonAsync("/api/account/register",
            new RegisterRequest("א", UniqueEmail(), "short", null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(json.RootElement.GetProperty("errors").TryGetProperty("Password", out _));
    }

    /// <summary>סיסמה שגויה מחזירה 401, ונכונה מחברת.</summary>
    [Fact]
    public async Task Login_WrongThenRightPassword()
    {
        var email = await RegisterAsync();
        using var browser = NewBrowser();

        var wrong = await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, "Wrong1234", false));
        var right = await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, Password, false));

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        var body = await right.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.False(body!.RequiresTwoFactor);
    }

    /// <summary>אחרי 5 סיסמאות שגויות החשבון ננעל, וגם הסיסמה הנכונה נדחית.</summary>
    [Fact]
    public async Task Login_AfterFiveFailures_IsLockedOut()
    {
        var email = await RegisterAsync();
        using var browser = NewBrowser();

        for (var i = 0; i < 5; i++)
        {
            await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, "Wrong1234", false));
        }

        var right = await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(email, Password, false));

        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
    }

    /// <summary>בלי התחברות me מחזיר 401, ואחרי התנתקות שוב 401.</summary>
    [Fact]
    public async Task Me_AnonymousAndAfterLogout_Returns401()
    {
        using var browser = NewBrowser();
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/account/me")).StatusCode);

        await browser.PostAsJsonAsync("/api/account/register", new RegisterRequest("א", UniqueEmail(), Password, null));
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/account/me")).StatusCode);

        await browser.PostAsync("/api/account/logout", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/account/me")).StatusCode);
    }

    /// <summary>לקוח מחובר לא נכנס לממשק הניהול (403), ואורח מקבל 401.</summary>
    [Fact]
    public async Task AdminEndpoint_CustomerGets403_AnonymousGets401()
    {
        using var customer = NewBrowser();
        await customer.PostAsJsonAsync("/api/account/register", new RegisterRequest("א", UniqueEmail(), Password, null));

        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/test-admin")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await NewBrowser().GetAsync("/test-admin")).StatusCode);
    }

    /// <summary>
    /// התהליך המלא של המנהלת הראשונה: נוצרה בלי סיסמה, קובעת סיסמה דרך קישור במייל, מתחברת, מקבלת קוד במייל,
    /// ורק אחרי הקוד נכנסת לממשק הניהול.
    /// </summary>
    [Fact]
    public async Task InitialAdmin_SetsPasswordByEmailAndSignsInWithCode()
    {
        using var browser = NewBrowser();

        var forgot = await browser.PostAsJsonAsync("/api/account/forgot-password", new ForgotPasswordRequest(ApiFixture.AdminEmail));
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        var resetUrl = new Uri((await LatestEmailDataAsync(ApiFixture.AdminEmail, EmailTemplateNames.PasswordReset))["url"]);
        Assert.StartsWith(ApiFixture.PublicBaseUrl + "/account/reset-password", resetUrl.ToString());
        var query = System.Web.HttpUtility.ParseQueryString(resetUrl.Query);

        var reset = await browser.PostAsJsonAsync("/api/account/reset-password",
            new ResetPasswordRequest(int.Parse(query["uid"]!), query["token"]!, "AdminPass1"));
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        var login = await browser.PostAsJsonAsync("/api/account/login", new LoginRequest(ApiFixture.AdminEmail, "AdminPass1", false));
        Assert.True((await login.Content.ReadFromJsonAsync<LoginResponse>())!.RequiresTwoFactor);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/test-admin")).StatusCode);

        var wrongCode = await browser.PostAsJsonAsync("/api/account/login/two-factor", new TwoFactorRequest("000000", false));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongCode.StatusCode);

        var code = (await LatestEmailDataAsync(ApiFixture.AdminEmail, EmailTemplateNames.TwoFactorCode))["code"];
        var verified = await browser.PostAsJsonAsync("/api/account/login/two-factor", new TwoFactorRequest(code, false));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.True((await verified.Content.ReadFromJsonAsync<CurrentUserDto>())!.IsAdmin);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/test-admin")).StatusCode);
    }

    /// <summary>"שכחתי סיסמה" למייל שלא רשום מחזיר 202 כמו תמיד, ולא נכנס מייל לתור.</summary>
    [Fact]
    public async Task ForgotPassword_UnknownEmail_Returns202WithoutEmail()
    {
        var email = UniqueEmail();

        var response = await NewBrowser().PostAsJsonAsync("/api/account/forgot-password", new ForgotPasswordRequest(email));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await using var db = fixture.CreateDbContext();
        Assert.False(await db.EmailOutbox.AnyAsync(m => m.To == email));
    }

    /// <summary>טוקן איפוס מזויף מחזיר 400.</summary>
    [Fact]
    public async Task ResetPassword_InvalidToken_Returns400()
    {
        var email = await RegisterAsync();
        await using var db = fixture.CreateDbContext();
        var userId = await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();

        var response = await NewBrowser().PostAsJsonAsync("/api/account/reset-password",
            new ResetPasswordRequest(userId, "not-a-real-token", "NewPass123"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>מעבר למכסת הבקשות בדקה מחזיר 429.</summary>
    [Fact]
    public async Task Login_TooManyRequests_Returns429()
    {
        using var factory = fixture.Factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthPermitPerMinute", "2"));
        using var browser = factory.CreateClient();
        var request = new LoginRequest(UniqueEmail(), "Wrong1234", false);

        await browser.PostAsJsonAsync("/api/account/login", request);
        await browser.PostAsJsonAsync("/api/account/login", request);
        var third = await browser.PostAsJsonAsync("/api/account/login", request);

        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    /// <summary>
    /// הבאג שנמצא בסקירה: Identity מחדש את העוגייה (כאן בכל בקשה, ובאתר כל 5 דקות) ומאבד את amr=mfa.
    /// הבדיקה מוודאת שהמנהלת נשארת עם גישה לניהול גם אחרי החידוש.
    /// </summary>
    [Fact]
    public async Task AdminAccess_SurvivesCookieRefresh()
    {
        using var factory = fixture.Factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        using var browser = factory.CreateClient();

        await SignInAsAdminAsync(browser);

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/test-admin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/test-admin")).StatusCode);
        Assert.True((await browser.GetFromJsonAsync<CurrentUserDto>("/api/account/me"))!.IsAdmin);
    }

    /// <summary>מייל עם גרש (o'brien@...) תקין, ונרשם בלי שגיאה בשדה הסיסמה.</summary>
    [Fact]
    public async Task Register_EmailWithApostrophe_Succeeds()
    {
        var email = $"o'brien-{Guid.NewGuid():N}@example.com";

        var response = await NewBrowser().PostAsJsonAsync("/api/account/register", new RegisterRequest("א", email, Password, null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>רושם לקוח חדש בדפדפן נפרד ומחזיר את המייל שלו.</summary>
    private async Task<string> RegisterAsync()
    {
        var email = UniqueEmail();
        using var browser = NewBrowser();
        var response = await browser.PostAsJsonAsync("/api/account/register", new RegisterRequest("לקוח", email, Password, null));
        response.EnsureSuccessStatusCode();
        return email;
    }

    /// <summary>מחבר את המנהלת בדפדפן שקיבל: קובע סיסמה דרך קישור האיפוס, נכנס, ומזין את הקוד מהמייל.</summary>
    private async Task SignInAsAdminAsync(HttpClient browser)
    {
        const string adminPassword = "AdminPass1";
        await browser.PostAsJsonAsync("/api/account/forgot-password", new ForgotPasswordRequest(ApiFixture.AdminEmail));
        var resetUrl = new Uri((await LatestEmailDataAsync(ApiFixture.AdminEmail, EmailTemplateNames.PasswordReset))["url"]);
        var query = System.Web.HttpUtility.ParseQueryString(resetUrl.Query);
        (await browser.PostAsJsonAsync("/api/account/reset-password",
            new ResetPasswordRequest(int.Parse(query["uid"]!), query["token"]!, adminPassword))).EnsureSuccessStatusCode();

        (await browser.PostAsJsonAsync("/api/account/login",
            new LoginRequest(ApiFixture.AdminEmail, adminPassword, false))).EnsureSuccessStatusCode();
        var code = (await LatestEmailDataAsync(ApiFixture.AdminEmail, EmailTemplateNames.TwoFactorCode))["code"];
        (await browser.PostAsJsonAsync("/api/account/login/two-factor", new TwoFactorRequest(code, false))).EnsureSuccessStatusCode();
    }

    /// <summary>הנתונים של המייל האחרון מהתבנית הזו שנכנס לתור עבור הכתובת, כמו שהמשתמש היה מקבל אותו.</summary>
    private async Task<Dictionary<string, string>> LatestEmailDataAsync(string to, string template)
    {
        await using var db = fixture.CreateDbContext();
        var payload = await db.EmailOutbox
            .Where(m => m.To == to && m.Template == template)
            .OrderByDescending(m => m.Id)
            .Select(m => m.PayloadJson)
            .FirstAsync();

        return JsonSerializer.Deserialize<Dictionary<string, string>>(payload)!;
    }
}
