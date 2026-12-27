using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Store.BL.Dtos.Account;
using Store.BL.Services.Email;
using Store.DAL.Entities;

namespace Store.Tests.Integration;

/// <summary>האזור האישי (T-37, F19, F21, D44) מול API ומסד אמיתיים: פרטים, כתובת שמורה והחלפת מייל באישור.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AccountProfileApiTests(ApiFixture fixture)
{
    private const string Password = "Secret123";

    /// <summary>מייל ייחודי.</summary>
    private static string UniqueEmail() => $"profile-{Guid.NewGuid():N}@example.com";

    /// <summary>דפדפן עם לקוח חדש מחובר; מחזיר גם את המייל.</summary>
    private async Task<(HttpClient Browser, string Email)> CustomerAsync()
    {
        var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var email = UniqueEmail();
        (await browser.PostAsJsonAsync("/api/account/register",
            new RegisterRequest("רחל כהן", email, Password, "050-123-4567", FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();
        return (browser, email);
    }

    /// <summary>
    /// פרטים וכתובת: הפרופיל מתחיל בלי כתובת; עדכון שם וטלפון (הטלפון נשמר בספרות); שמירה, החלפה ומחיקה של הכתובת;
    /// קלט לא תקין = 400; בלי התחברות = 401.
    /// </summary>
    [Fact]
    public async Task ProfileAndAddress()
    {
        var (browser, email) = await CustomerAsync();
        using (browser)
        {
            var profile = (await browser.GetFromJsonAsync<AccountProfileDto>("/api/account/profile"))!;
            Assert.Equal(("רחל כהן", email, "0501234567"), (profile.FullName, profile.Email, profile.Phone));
            Assert.Null(profile.Address);

            var updated = await browser.PutAsJsonAsync("/api/account/profile", new UpdateProfileRequest("רחל לוי", "052-765-4321"));
            Assert.Equal(("רחל לוי", "0527654321"),
                ((await updated.Content.ReadFromJsonAsync<AccountProfileDto>())!.FullName, (await browser.GetFromJsonAsync<AccountProfileDto>("/api/account/profile"))!.Phone));
            Assert.Equal(HttpStatusCode.BadRequest,
                (await browser.PutAsJsonAsync("/api/account/profile", new UpdateProfileRequest("רחל", "12"))).StatusCode);

            var saved = await browser.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("בני ברק", "רבי עקיבא 10", "3", true, " "));
            Assert.Equal(new SavedAddressDto("בני ברק", "רבי עקיבא 10", "3", true, null),
                (await saved.Content.ReadFromJsonAsync<AccountProfileDto>())!.Address);
            await browser.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("ירושלים", "יפו 1", null, false, "דלת אחורית"));
            Assert.Equal(new SavedAddressDto("ירושלים", "יפו 1", null, false, "דלת אחורית"),
                (await browser.GetFromJsonAsync<AccountProfileDto>("/api/account/profile"))!.Address);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await browser.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("", "יפו 1", null, false, null))).StatusCode);

            var deleted = await browser.DeleteAsync("/api/account/address");
            Assert.Null((await deleted.Content.ReadFromJsonAsync<AccountProfileDto>())!.Address);
        }

        using var guest = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/account/profile")).StatusCode);
    }

    /// <summary>
    /// החלפת מייל: הבקשה שולחת קישור לכתובת החדשה ולא משנה עדיין כלום; האישור מחליף את המייל, ומעכשיו נכנסים עם החדש
    /// ולא עם הישן. כתובת של חשבון אחר = 409; קישור עם טוקן שגוי = 400; שימוש חוזר בקישור = 400.
    /// </summary>
    [Fact]
    public async Task EmailChange_ConfirmedByLink()
    {
        var (browser, email) = await CustomerAsync();
        var (other, otherEmail) = await CustomerAsync();
        other.Dispose();
        var newEmail = UniqueEmail();
        using (browser)
        {
            Assert.Equal(HttpStatusCode.Conflict,
                (await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(otherEmail))).StatusCode);

            Assert.Equal(HttpStatusCode.Accepted,
                (await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(newEmail))).StatusCode);
            Assert.Equal(email, (await browser.GetFromJsonAsync<AccountProfileDto>("/api/account/profile"))!.Email);

            var query = await LinkAsync(newEmail);
            var userId = int.Parse(query["uid"]!);
            Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/account/email-change/confirm",
                new ConfirmEmailChangeRequest(userId, newEmail, "wrong-token"))).StatusCode);

            var confirm = new ConfirmEmailChangeRequest(userId, query["email"], query["token"]);
            Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsJsonAsync("/api/account/email-change/confirm", confirm)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/account/email-change/confirm", confirm)).StatusCode);
        }

        using var fresh = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.Unauthorized, (await fresh.PostAsJsonAsync("/api/account/login",
            new LoginRequest(email, Password, false))).StatusCode);
        var newLogin = await fresh.PostAsJsonAsync("/api/account/login", new LoginRequest(newEmail, Password, false));
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.Equal(newEmail, (await fresh.GetFromJsonAsync<CurrentUserDto>("/api/account/me"))!.Email);

        // הכתובת הישנה מקבלת הודעה שהמייל הוחלף.
        await fixture.LatestEmailDataAsync(email, EmailTemplateNames.EmailChanged);
    }

    /// <summary>
    /// בקשה שנייה מבטלת את הקישור הראשון; אחרי 3 בקשות בשעה = 429; כתובת שנרשמה בינתיים לחשבון אחר = 409 באישור; חשבון
    /// ניהול לא מחליף מייל מכאן (403); מייל לא תקין = 400.
    /// </summary>
    [Fact]
    public async Task EmailChange_LinksThrottleAndAdmins()
    {
        var (browser, _) = await CustomerAsync();
        using (browser)
        {
            var first = UniqueEmail();
            var second = UniqueEmail();
            await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(first));
            var firstLink = await LinkAsync(first);
            await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(second));
            Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/account/email-change/confirm",
                new ConfirmEmailChangeRequest(int.Parse(firstLink["uid"]!), first, firstLink["token"]))).StatusCode);

            var secondLink = await LinkAsync(second);
            var (taker, _) = await RegisterAsync(second);
            taker.Dispose();
            Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync("/api/account/email-change/confirm",
                new ConfirmEmailChangeRequest(int.Parse(secondLink["uid"]!), second, secondLink["token"]))).StatusCode);

            Assert.Equal(HttpStatusCode.Accepted,
                (await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(UniqueEmail()))).StatusCode);
            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(UniqueEmail()))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await browser.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest("not-an-email"))).StatusCode);
        }

        using var admin = await fixture.CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(UniqueEmail()))).StatusCode);
    }

    /// <summary>שתי שמירות כתובת במקביל לאותו חשבון: שתיהן מצליחות, ונשארת כתובת אחת.</summary>
    [Fact]
    public async Task Address_ParallelSaves()
    {
        var (browser, email) = await CustomerAsync();
        using (browser)
        {
            var responses = await Task.WhenAll(
                browser.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("חיפה", "הרצל 1", null, false, null)),
                browser.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("חיפה", "הרצל 2", null, false, null)));
            Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        }

        await using var db = fixture.CreateDbContext();
        Assert.Equal(1, db.UserAddresses.Count(a => a.User.NormalizedEmail == email.ToUpperInvariant()));
    }

    /// <summary>
    /// מחיקת חשבון (D81): סיסמה שגויה = 400 והחשבון נשאר; עם הסיסמה = 204, העוגייה מתבטלת ואי אפשר להתחבר. הכתובת והסל
    /// נמחקים; הזמנה שנמסרה והזמנה שממתינה לתשלום נשארות עם הפרטים להובלה, בלי קשר לחשבון; ואפשר להירשם שוב עם אותו מייל.
    /// </summary>
    [Fact]
    public async Task DeleteAccount_KeepsOrdersWithoutAccount()
    {
        var (browser, email) = await CustomerAsync();
        int delivered, pending, userId;
        using (browser)
        {
            await browser.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("בני ברק", "רבי עקיבא 10", null, false, null));
            userId = await UserIdAsync(email);
            delivered = await AddOrderAsync(userId, OrderStatus.Delivered);
            pending = await AddOrderAsync(userId, OrderStatus.PendingPayment);

            Assert.Equal(HttpStatusCode.BadRequest,
                (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest("Wrong123"))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(""))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/account/profile")).StatusCode);

            Assert.Equal(HttpStatusCode.NoContent,
                (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(Password))).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/account/me")).StatusCode);
        }

        await using (var db = fixture.CreateDbContext())
        {
            Assert.False(await db.Users.AnyAsync(u => u.Id == userId));
            Assert.False(await db.UserAddresses.AnyAsync(a => a.UserId == userId));
            Assert.False(await db.Carts.AnyAsync(c => c.UserId == userId));
            var kept = await db.Orders.AsNoTracking().Where(o => o.Id == delivered || o.Id == pending).ToListAsync();
            Assert.Equal(2, kept.Count);
            Assert.All(kept, o => Assert.Equal((null as int?, "רחל", "בני ברק"), (o.UserId, o.FirstName, o.City)));
        }

        using var fresh = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await fresh.PostAsJsonAsync("/api/account/login", new LoginRequest(email, Password, false))).StatusCode);
        var (again, _) = await RegisterAsync(email);
        again.Dispose();
    }

    /// <summary>
    /// הזמנה ששולמה ועוד לא נמסרה חוסמת את המחיקה (409) והחשבון נשאר; חשבון ניהול לא נמחק מכאן (403); בלי התחברות = 401.
    /// </summary>
    [Fact]
    public async Task DeleteAccount_BlockedForActiveOrdersAndAdmins()
    {
        var (browser, email) = await CustomerAsync();
        using (browser)
        {
            await AddOrderAsync(await UserIdAsync(email), OrderStatus.DeliveryScheduled);
            Assert.Equal(HttpStatusCode.Conflict,
                (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(Password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/account/profile")).StatusCode);
        }

        using var admin = await fixture.CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(ApiFixture.AdminPassword))).StatusCode);

        using var guest = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(Password))).StatusCode);
    }

    /// <summary>5 סיסמאות שגויות נועלות את החשבון (429), ואז גם הסיסמה הנכונה לא מוחקת אותו.</summary>
    [Fact]
    public async Task DeleteAccount_WrongPasswordsLockTheAccount()
    {
        var (browser, _) = await CustomerAsync();
        using (browser)
        {
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(HttpStatusCode.BadRequest,
                    (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest("Wrong123"))).StatusCode);
            }

            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest("Wrong123"))).StatusCode);
            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await browser.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest(Password))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/account/profile")).StatusCode);
        }
    }

    /// <summary>כל פעולות האזור האישי דורשות התחברות.</summary>
    [Fact]
    public async Task Anonymous_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.PutAsJsonAsync("/api/account/profile", new UpdateProfileRequest("א", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.PutAsJsonAsync("/api/account/address", new SaveAddressRequest("א", "ב", null, false, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.DeleteAsync("/api/account/address")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.PostAsJsonAsync("/api/account/email-change", new RequestEmailChangeRequest(UniqueEmail()))).StatusCode);
    }

    /// <summary>הפרמטרים של הקישור האחרון לכתובת, מה-Fragment (#) שלו.</summary>
    private async Task<System.Collections.Specialized.NameValueCollection> LinkAsync(string email)
    {
        var link = new Uri((await fixture.LatestEmailDataAsync(email, EmailTemplateNames.EmailChange))["url"]);
        return System.Web.HttpUtility.ParseQueryString(link.Fragment.TrimStart('#'));
    }

    /// <summary>המזהה של המשתמש לפי המייל.</summary>
    private async Task<int> UserIdAsync(string email)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Users.Where(u => u.NormalizedEmail == email.ToUpperInvariant()).Select(u => u.Id).SingleAsync();
    }

    /// <summary>מוסיף ישירות במסד הזמנה (בלי שורות) של המשתמש בסטטוס נתון, ומחזיר את המזהה שלה.</summary>
    private async Task<int> AddOrderAsync(int userId, OrderStatus status)
    {
        await using var db = fixture.CreateDbContext();
        var now = DateTime.UtcNow;
        var order = new Order
        {
            UserId = userId, Status = status, FirstName = "רחל", LastName = "כהן", Phone = "0501234567",
            Email = "rachel@example.com", City = "בני ברק", Street = "רבי עקיבא 10", TermsAcceptedAt = now,
            Subtotal = 100, Total = 100, CreatedAt = now, UpdatedAt = now,
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    /// <summary>נרשם עם מייל נתון.</summary>
    private async Task<(HttpClient Browser, string Email)> RegisterAsync(string email)
    {
        var browser = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await browser.PostAsJsonAsync("/api/account/register",
            new RegisterRequest("לקוח", email, Password, null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();
        return (browser, email);
    }
}
