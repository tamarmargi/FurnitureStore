using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Leads;
using Store.BL.Services.Email;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות הפניות מהאתר (T-24, F10, F11, F23, F39) מול API ומסד אמיתיים: שמירה, מייל לחנות, סימון ספאם, ובדיקות
/// הטופס.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class LeadsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static bool _seeded;

    /// <summary>נתוני בדיקה פעם אחת למחלקה.</summary>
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

    /// <summary>אין מה לנקות: כל בדיקה מזוהה לפי שם ייחודי.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>מוצר מוצג באתר מהסוג שהתבקש.</summary>
    private async Task<Product> PublishedProductAsync(SaleType saleType)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Products.AsNoTracking()
            .Where(p => p.Status == ProductStatus.Published && p.SaleType == saleType)
            .OrderBy(p => p.Id)
            .FirstAsync();
    }

    /// <summary>שולח פנייה מדפדפן חדש.</summary>
    private Task<HttpResponseMessage> PostAsync(CreateLeadRequest request) =>
        fixture.Factory.CreateClient().PostAsJsonAsync("/api/leads", request);

    /// <summary>שם ייחודי לבדיקה, כדי למצוא את הפנייה שלה במסד.</summary>
    private static string UniqueName() => $"לקוחה {Guid.NewGuid():N}"[..20];

    /// <summary>הפנייה לפי השם, עם ההיסטוריה.</summary>
    private async Task<Lead> LoadLeadAsync(string name)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Leads.AsNoTracking().Include(l => l.StatusHistory).SingleAsync(l => l.Name == name);
    }

    /// <summary>נתוני המייל לחנות על הפנייה של הלקוחה הזו (לפי החלק הלועזי של השם, כי ה-JSON מקודד עברית).</summary>
    private async Task<Dictionary<string, string>> StoreEmailAsync(string name)
    {
        await using var db = fixture.CreateDbContext();
        var payload = await db.EmailOutbox.AsNoTracking()
            .Where(m => m.Template == EmailTemplateNames.StoreNewLead && m.To == ApiFixture.StoreNotificationEmail
                        && m.PayloadJson.Contains(name.Substring(6)))
            .Select(m => m.PayloadJson)
            .SingleAsync();
        return JsonSerializer.Deserialize<Dictionary<string, string>>(payload)!;
    }

    /// <summary>
    /// שאלה על מוצר שעברה את Turnstile: 202, הפנייה נשמרת חדשה ולא ספאם עם הטלפון בספרות, הבחירות ומועד ההסכמה, ומייל
    /// לחנות עם פרטי הקשר, שם המוצר וקישור אליו.
    /// </summary>
    [Fact]
    public async Task Question_IsSavedAndEmailedToStore()
    {
        var product = await PublishedProductAsync(SaleType.Purchase);
        var name = UniqueName();

        var response = await PostAsync(new CreateLeadRequest
        {
            Type = LeadTypes.Question,
            ProductId = product.Id,
            Options = new() { ["צבע"] = "אפור" },
            Name = name,
            Phone = "050-123-4567",
            Email = "dana@example.com",
            Message = "האם יש במידה 140?",
            Consent = true,
            TurnstileToken = FakeTurnstileVerifier.PassToken,
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var lead = await LoadLeadAsync(name);
        Assert.Equal((LeadType.Question, LeadStatus.New, false, "0501234567", product.Id),
            (lead.Type, lead.Status, lead.IsSpam, lead.Phone, lead.ProductId));
        Assert.Contains("אפור", lead.OptionsSnapshot);
        Assert.True(lead.ConsentAt > DateTime.UtcNow.AddMinutes(-1));
        Assert.Equal(LeadStatus.New, Assert.Single(lead.StatusHistory).NewStatus);

        var email = await StoreEmailAsync(name);
        Assert.Equal(("false", "0501234567", "dana@example.com", product.Name), (email["spam"], email["phone"], email["email"], email["productName"]));
        Assert.EndsWith($"/product/{product.Slug}", email["productUrl"]);
        Assert.Equal("צבע: אפור", email["options"]);
    }

    /// <summary>הצעת מחיר שומרת עיר ומידות רצויות בשדות נפרדים (F11).</summary>
    [Fact]
    public async Task Quote_SavesCityAndDimensions()
    {
        var product = await PublishedProductAsync(SaleType.Quote);
        var name = UniqueName();

        var response = await PostAsync(new CreateLeadRequest
        {
            Type = LeadTypes.Quote,
            ProductId = product.Id,
            Name = name,
            Phone = "0521234567",
            Email = "quote@example.com",
            City = " בני ברק ",
            DesiredDimensions = "180 על 200",
            Consent = true,
            TurnstileToken = FakeTurnstileVerifier.PassToken,
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var lead = await LoadLeadAsync(name);
        Assert.Equal((LeadType.Quote, "בני ברק", "180 על 200", (string?)null), (lead.Type, lead.City, lead.DesiredDimensions, lead.Message));
    }

    /// <summary>הצעת מחיר למוצר שנמכר באתר: 400, ושום פנייה לא נשמרת.</summary>
    [Fact]
    public async Task Quote_ForPurchasableProduct_IsRejected()
    {
        var product = await PublishedProductAsync(SaleType.Purchase);
        var name = UniqueName();

        var response = await PostAsync(new CreateLeadRequest
        {
            Type = LeadTypes.Quote,
            ProductId = product.Id,
            Name = name,
            Phone = "0521234567",
            Email = "quote@example.com",
            City = "בני ברק",
            Consent = true,
            TurnstileToken = FakeTurnstileVerifier.PassToken,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = fixture.CreateDbContext();
        Assert.False(await db.Leads.AnyAsync(l => l.Name == name));
    }

    /// <summary>
    /// בדיקת ספאם שנכשלה (טוקן חסר או שגוי): הפנייה לא נחסמת (202), נשמרת מסומנת כספאם, והמייל לחנות יוצא עם סימון.
    /// Cloudflare לא זמין: לא מסמנים ספאם, כדי לא לאבד פנייה אמיתית.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("forged", true)]
    [InlineData(FakeTurnstileVerifier.UnavailableToken, false)]
    public async Task Turnstile_MarksSpamWithoutBlocking(string? token, bool spam)
    {
        var name = UniqueName();

        var response = await PostAsync(new CreateLeadRequest
        {
            Type = LeadTypes.Contact,
            Name = name,
            Phone = "0501234567",
            Email = "contact@example.com",
            Message = "מתי אפשר להגיע לאולם התצוגה?",
            Consent = true,
            TurnstileToken = token,
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(spam, (await LoadLeadAsync(name)).IsSpam);
        Assert.Equal(spam ? "true" : "false", (await StoreEmailAsync(name))["spam"]);
    }

    /// <summary>
    /// טלפון לא חובה (D71): פנייה בלי טלפון נשמרת עם טלפון ריק, והמייל לחנות יוצא בלי טלפון ועם המייל של הלקוח.
    /// </summary>
    [Fact]
    public async Task PhoneIsOptional()
    {
        var name = UniqueName();

        var response = await PostAsync(new CreateLeadRequest
        {
            Type = LeadTypes.Contact,
            Name = name,
            Email = "nophone@example.com",
            Message = "אפשר לחזור אליי במייל?",
            Consent = true,
            TurnstileToken = FakeTurnstileVerifier.PassToken,
        });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(("", "nophone@example.com"), ((await LoadLeadAsync(name)).Phone, (await LoadLeadAsync(name)).Email));
        var email = await StoreEmailAsync(name);
        Assert.Equal(("", "nophone@example.com"), (email["phone"], email["email"]));
    }

    /// <summary>טופס לא תקין: 400, ושום פנייה לא נשמרת.</summary>
    [Theory]
    [InlineData("no-consent")]
    [InlineData("bad-phone")]
    [InlineData("no-email")]
    [InlineData("bad-email")]
    [InlineData("unknown-type")]
    [InlineData("question-without-message")]
    [InlineData("contact-with-product")]
    [InlineData("quote-without-city")]
    [InlineData("unknown-product")]
    [InlineData("duplicate-option")]
    [InlineData("long-options")]
    public async Task InvalidForm_Returns400(string scenario)
    {
        var product = await PublishedProductAsync(SaleType.Purchase);
        var name = UniqueName();
        var valid = new CreateLeadRequest
        {
            Type = LeadTypes.Question,
            ProductId = product.Id,
            Name = name,
            Phone = "0501234567",
            Email = "valid@example.com",
            Message = "שאלה",
            Consent = true,
            TurnstileToken = FakeTurnstileVerifier.PassToken,
        };
        var request = scenario switch
        {
            "no-consent" => valid with { Consent = false },
            "bad-phone" => valid with { Phone = "12" },
            "no-email" => valid with { Email = " " },
            "bad-email" => valid with { Email = "no-at-sign" },
            "unknown-type" => valid with { Type = "complaint" },
            "question-without-message" => valid with { Message = " " },
            "contact-with-product" => valid with { Type = LeadTypes.Contact },
            "quote-without-city" => valid with { Type = LeadTypes.Quote },
            "duplicate-option" => valid with { Options = new() { ["צבע"] = "אפור", ["צבע "] = "לבן" } },
            "long-options" => valid with
            {
                Options = Enumerable.Range(0, 10).ToDictionary(i => $"{i}{new string('<', 90)}", _ => new string('"', 100)),
            },
            _ => valid with { ProductId = 999_999_999 },
        };

        var response = await PostAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var db = fixture.CreateDbContext();
        Assert.False(await db.Leads.AnyAsync(l => l.Name == name));
    }
}
