using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Attributes;
using Store.BL.Dtos.Categories;
using Store.BL.Dtos.Products;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות טופס העריכה של מוצר (T-42, F26, R6, R7, D39) מול API ומסד אמיתיים: יצירה כטיוטה ופרסום, מאפייני הקטגוריה,
/// שינוי כתובת (301), התנגשויות (409), שכפול, יומן ושחזור, ומחיקה. כל בדיקה יוצרת קטגוריה ומאפיינים משלה.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminProductEditApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>קטגוריה עם צבע (וריאציה), ידיות (אפשרות מחיר) וחומר (מידע, חובה).</summary>
    private sealed record Setup(int CategoryId, AdminAttributeDto Color, AdminAttributeDto Handles, AdminAttributeDto Material);

    /// <summary>קטלוג לדוגמה אם המסד ריק, דפדפן מנהלת, ותגית ייחודית למק"טים ולכתובות של הבדיקה.</summary>
    public async Task InitializeAsync()
    {
        await using (var db = fixture.CreateDbContext())
        {
            if (!await db.Products.AnyAsync())
            {
                await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
                fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();
            }
        }

        _admin = await fixture.CreateAdminClientAsync();
        _tag = "E" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>קטגוריה ושלושה מאפיינים משויכים אליה, דרך ה-API.</summary>
    private async Task<Setup> SetupAsync()
    {
        var category = await PostAsync<AdminCategoryDto>("/api/admin/categories", new SaveCategoryRequest(null,
            $"קטגוריה {_tag}", $"edit-{_tag.ToLowerInvariant()}", null, null, null, true, true, null, null, null, null));
        var color = await AttributeAsync("צבע", "Option", "אפור", "שחור", "לבן");
        var handles = await AttributeAsync("ידיות", "Option", "זהב");
        var material = await AttributeAsync("חומר", "Option", "עץ", "מתכת");

        var bindings = await _admin.GetFromJsonAsync<CategoryAttributesDto>($"/api/admin/categories/{category.Id}/attributes");
        var bound = await _admin.PutAsJsonAsync($"/api/admin/categories/{category.Id}/attributes", new UpdateCategoryAttributesRequest(
        [
            new CategoryBindingRequest(color.Id, false, true, "Variant", true),
            new CategoryBindingRequest(handles.Id, false, false, "PriceOption", true),
            new CategoryBindingRequest(material.Id, true, false, "Info", true),
        ], bindings!.RowVersion));
        Assert.Equal(HttpStatusCode.OK, bound.StatusCode);
        return new Setup(category.Id, color, handles, material);
    }

    /// <summary>מאפיין עם ערכים, דרך ה-API.</summary>
    private Task<AdminAttributeDto> AttributeAsync(string name, string type, params string[] values) =>
        PostAsync<AdminAttributeDto>("/api/admin/attributes", new SaveAttributeRequest($"{name} {_tag}", null, type, null, true,
            values.Select(v => new SaveAttributeOptionRequest(null, v, null, null, true)).ToList(), null));

    /// <summary>POST שמצפה ל-201 ומחזיר את הגוף.</summary>
    private async Task<T> PostAsync<T>(string url, object body)
    {
        var response = await _admin.PostAsJsonAsync(url, body);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    /// <summary>מוצר מלא לפרסום: שתי וריאציות בצבעים, ידיות, תוספת, חומר ותמונה של הצבע השני.</summary>
    private SaveProductRequest Full(Setup s, string status = "Published") => new(
        $"ספה רומא {_tag}", $"{_tag}-SF", null, "ספה נוחה", "<p>תיאור <script>alert(1)</script><b>מודגש</b></p>", null, null,
        [s.CategoryId], null, "Purchase", status, ["New"], 5, 14, 21, 200, 90, 85, 250m, null, null, null,
        [
            new ProductVariantData(null, $"{_tag}-SF-G", 3290, 2990, 4, true, null, null,
                [new VariantOptionData(s.Color.Id, s.Color.Options[0].Id)], null),
            new ProductVariantData(null, $"{_tag}-SF-B", 3490, null, null, true, null, null,
                [new VariantOptionData(s.Color.Id, s.Color.Options[1].Id)], null),
        ],
        [new ProductPriceOptionData(s.Handles.Id, s.Handles.Options[0].Id, 150, true)],
        [new ProductAddonData(null, "פינוי ספה ישנה", 200, true)],
        [new ProductAttributeValueData(s.Material.Id, [s.Material.Options[0].Id], null, null, null)],
        [
            new ProductImageData("/images/sofa-main.webp", "ספה", true, null),
            new ProductImageData("/images/sofa-black.webp", null, false, s.Color.Options[1].Id),
        ],
        [],
        null);

    /// <summary>הבקשה לעדכון מהמצב שנטען, אחרי שינוי.</summary>
    private static SaveProductRequest UpdateOf(AdminProductDto p) => Store.BL.Mapping.AdminProductMapping.ToRequest(p) with
    {
        RowVersion = p.RowVersion,
        Variants = p.Variants,
    };

    /// <summary>המוצר דרך ה-API.</summary>
    private async Task<AdminProductDto> GetAsync(int id) =>
        (await _admin.GetFromJsonAsync<AdminProductDto>($"/api/admin/products/{id}"))!;

    /// <summary>השדה הראשון שה-422 (או ה-400) מצביע עליו.</summary>
    private static async Task<string> ErrorFieldAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("errors").EnumerateObject().First().Name;
    }

    /// <summary>
    /// מוצר מלא נוצר ומתפרסם: כתובת מהשם, HTML מסונן, מחיר "החל מ" מחושב, וכל הרשימות חוזרות בטופס; עמוד המוצר באתר
    /// מוצג. טיוטה נשמרת בלי מק"ט, מחיר ותמונה, ושתי טיוטות בלי מק"ט לא מתנגשות; פרסום בלי תמונה = 422.
    /// </summary>
    [Fact]
    public async Task Create_PublishedAndDrafts()
    {
        var s = await SetupAsync();

        var product = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));

        Assert.Equal("Published", product.Status);
        Assert.StartsWith("sfa-roma-", product.Slug);
        Assert.Equal($"/product/{product.Slug}", product.SitePath);
        Assert.DoesNotContain("script", product.Description);
        Assert.Contains("<b>מודגש</b>", product.Description);
        Assert.Equal(2, product.Variants.Count);
        Assert.Equal([s.CategoryId], product.CategoryIds);
        Assert.Equal(["New"], product.Labels);
        Assert.Single(product.PriceOptions);
        Assert.Equal("פינוי ספה ישנה", Assert.Single(product.Addons).Name);
        Assert.Equal(s.Color.Options[1].Id, product.Images[1].OptionId);
        var loaded = await GetAsync(product.Id);
        Assert.Equal(product.RowVersion, loaded.RowVersion);
        Assert.Equal(product.Variants.Select(v => (v.Id, v.Sku, v.Price, v.SalePrice, v.Stock, v.RowVersion)),
            loaded.Variants.Select(v => (v.Id, v.Sku, v.Price, v.SalePrice, v.Stock, v.RowVersion)));
        Assert.Equal(product.Images, loaded.Images);
        Assert.Equal(product.Addons.Select(a => (a.Id, a.Name, a.PriceDelta)), loaded.Addons.Select(a => (a.Id, a.Name, a.PriceDelta)));
        Assert.Equal(s.Material.Options[0].Id, Assert.Single(Assert.Single(loaded.Attributes).OptionIds!));

        using var guest = fixture.Factory.CreateClient();
        var page = await guest.GetAsync($"/api/products/{product.Slug}");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        await using (var db = fixture.CreateDbContext())
        {
            var saved = await db.Products.SingleAsync(p => p.Id == product.Id);
            Assert.Equal(2990, saved.EffectiveMinPrice);
            Assert.True(saved.IsInStock);
            Assert.Contains("SF", saved.SearchText, StringComparison.OrdinalIgnoreCase);
        }

        var draft = Full(s, "Draft") with
        {
            Name = $"טיוטה {_tag}",
            Sku = "",
            Variants = [new ProductVariantData(null, null, null, null, null, true, null, null,
                [new VariantOptionData(s.Color.Id, s.Color.Options[0].Id)], null)],
            Images = [],
            Attributes = [],
        };
        var first = await PostAsync<AdminProductDto>("/api/admin/products", draft);
        var second = await PostAsync<AdminProductDto>("/api/admin/products", draft);
        Assert.Equal("", first.Sku);
        Assert.Equal(first.Slug + "-2", second.Slug);

        var publish = await _admin.PutAsJsonAsync($"/api/admin/products/{first.Id}", UpdateOf(first) with
        {
            Status = "Published",
            Sku = $"{_tag}-DR",
            Variants = [first.Variants[0] with { Sku = $"{_tag}-DR-1", Price = 1000 }],
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, publish.StatusCode);
        Assert.Equal("Images", await ErrorFieldAsync(publish));
    }

    /// <summary>
    /// עדכון: שינוי כתובת של מוצר מפורסם רושם 301 מהכתובת הישנה; וריאציה שהוסרה נמחקת; מק"ט של מוצר אחר = 422 על השדה;
    /// RowVersion ישן = 409 עם המצב העדכני; מלאי שירד בינתיים (הזמנה) = 409, בלי לדרוס אותו.
    /// </summary>
    [Fact]
    public async Task Update_SlugRedirect_Conflicts()
    {
        var s = await SetupAsync();
        var product = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));
        var other = await PostAsync<AdminProductDto>("/api/admin/products", Full(s) with
        {
            Name = $"כורסה {_tag}",
            Sku = $"{_tag}-OT",
            Variants = [Full(s).Variants![0] with { Sku = $"{_tag}-OT-1" }],
            Images = [Full(s).Images![0]],
        });

        var newSlug = $"sofa-rome-{_tag.ToLowerInvariant()}";
        var response = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(product) with
        {
            Slug = newSlug,
            Variants = [product.Variants[0] with { Price = 3390 }],
            Images = [product.Images[0]],
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AdminProductDto>())!;
        Assert.Equal(newSlug, updated.Slug);
        Assert.Equal(3390, Assert.Single(updated.Variants).Price);
        Assert.Equal(product.Variants[0].Id, updated.Variants[0].Id);

        using var guest = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var old = await guest.GetAsync($"/api/products/{product.Slug}");
        Assert.Equal(HttpStatusCode.MovedPermanently, old.StatusCode);
        Assert.Equal($"/api/products/{newSlug}", old.Headers.Location?.OriginalString);

        var taken = await _admin.PutAsJsonAsync($"/api/admin/products/{updated.Id}", UpdateOf(updated) with
        {
            Variants = [updated.Variants[0] with { Sku = other.Variants[0].Sku }],
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, taken.StatusCode);
        Assert.Equal("Variants[0].Sku", await ErrorFieldAsync(taken));

        var stale = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(product));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using (var doc = JsonDocument.Parse(await stale.Content.ReadAsStringAsync()))
        {
            Assert.Equal(newSlug, doc.RootElement.GetProperty("current").GetProperty("slug").GetString());
        }

        await using (var db = fixture.CreateDbContext())
        {
            var variant = await db.ProductVariants.SingleAsync(v => v.Id == updated.Variants[0].Id);
            variant.Stock = 1;
            await db.SaveChangesAsync();
        }

        var sold = await _admin.PutAsJsonAsync($"/api/admin/products/{updated.Id}", UpdateOf(updated) with { Name = "שם חדש" });
        Assert.Equal(HttpStatusCode.Conflict, sold.StatusCode);
        Assert.Equal(1, (await GetAsync(updated.Id)).Variants[0].Stock);
    }

    /// <summary>
    /// החלפת מק"טים בין שתי וריאציות של אותו מוצר נשמרת (בלי התנגשות באינדקס). וריאציה שנמחקה מהטופס: שורת ההזמנה
    /// שומרת את הנתונים בלי קישור, והשורה בסל נמחקת.
    /// </summary>
    [Fact]
    public async Task Variants_SwapSkus_AndDeleteVariantInOrderAndCart()
    {
        var s = await SetupAsync();
        var product = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));
        var (gray, black) = (product.Variants[0], product.Variants[1]);

        var swap = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(product) with
        {
            Variants = [gray with { Sku = black.Sku }, black with { Sku = gray.Sku }],
        });
        Assert.True(swap.StatusCode == HttpStatusCode.OK, await swap.Content.ReadAsStringAsync());
        var swapped = (await swap.Content.ReadFromJsonAsync<AdminProductDto>())!;
        Assert.Equal([black.Sku, gray.Sku], swapped.Variants.Select(v => v.Sku));

        int orderItemId, cartItemId;
        await using (var db = fixture.CreateDbContext())
        {
            var orderItem = await db.OrderItems.OrderBy(i => i.Id).FirstAsync();
            orderItem.VariantId = black.Id;
            var cart = new Store.DAL.Entities.Cart { AnonymousToken = Guid.NewGuid(), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            db.Carts.Add(cart);
            var cartItem = new Store.DAL.Entities.CartItem { Cart = cart, VariantId = black.Id!.Value, Quantity = 1, CreatedAt = DateTime.UtcNow };
            db.CartItems.Add(cartItem);
            await db.SaveChangesAsync();
            (orderItemId, cartItemId) = (orderItem.Id, cartItem.Id);
        }

        var removed = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(swapped) with
        {
            Variants = [swapped.Variants[0]],
            Images = [swapped.Images[0]],
        });
        Assert.True(removed.StatusCode == HttpStatusCode.OK, await removed.Content.ReadAsStringAsync());

        await using (var db = fixture.CreateDbContext())
        {
            var orderItem = await db.OrderItems.SingleAsync(i => i.Id == orderItemId);
            Assert.Null(orderItem.VariantId);
            Assert.False(await db.CartItems.AnyAsync(i => i.Id == cartItemId));
            Assert.False(await db.ProductVariants.AnyAsync(v => v.Id == black.Id));
        }
    }

    /// <summary>
    /// שחזור של גרסה עם וריאציה שנמחקה מאז: הווריאציה נוצרת מחדש עם מלאי 0. כתובת שנוצרת אוטומטית לא לוקחת כתובת ישנה
    /// של מוצר אחר (שיש ממנה הפניה), וטיוטה עם כתובת כזו לא מוחקת את ההפניה.
    /// </summary>
    [Fact]
    public async Task Restore_RecreatesDeletedVariant_AndSlugsKeepRedirects()
    {
        var s = await SetupAsync();
        var product = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));
        var removed = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(product) with
        {
            Variants = [product.Variants[1]],
            Slug = product.Slug + "-new",
        });
        var updated = (await removed.Content.ReadFromJsonAsync<AdminProductDto>())!;

        var history = (await _admin.GetFromJsonAsync<List<ProductHistoryEntryDto>>($"/api/admin/products/{product.Id}/history"))!;
        var restore = await _admin.PostAsJsonAsync($"/api/admin/products/{product.Id}/history/{history[^1].Id}/restore",
            new RestoreProductRequest(updated.RowVersion));
        Assert.True(restore.StatusCode == HttpStatusCode.OK, await restore.Content.ReadAsStringAsync());
        var restored = (await restore.Content.ReadFromJsonAsync<AdminProductDto>())!;
        Assert.Equal(2, restored.Variants.Count);
        Assert.NotEqual(product.Variants[0].Id, restored.Variants[0].Id);
        Assert.Equal(0, restored.Variants[0].Stock);
        Assert.Equal(product.Variants[0].Sku, restored.Variants[0].Sku);
        Assert.Equal(product.Variants[1].Id, restored.Variants[1].Id);
        Assert.Equal(product.Slug, restored.Slug);

        // הכתובת עוברת שוב לכתובת חדשה; הישנה (product.Slug) נשארת הפניה.
        var moved = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(restored) with
        {
            Slug = product.Slug + "-final",
        });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        var copyOfName = await PostAsync<AdminProductDto>("/api/admin/products", Full(s, "Draft") with
        {
            Sku = "", Variants = [], Images = [], Attributes = [],
        });
        Assert.NotEqual(product.Slug, copyOfName.Slug);

        await PostAsync<AdminProductDto>("/api/admin/products", Full(s, "Draft") with
        {
            Name = $"טיוטה {_tag}", Slug = product.Slug, Sku = "", Variants = [], Images = [], Attributes = [],
        });
        await using var db = fixture.CreateDbContext();
        Assert.True(await db.UrlRedirects.AnyAsync(r => r.OldPath == $"/product/{product.Slug}"));
    }

    /// <summary>
    /// שכפול: טיוטה חדשה עם "(עותק)", בלי מק"טים, מלאי 0 (ייצור לפי הזמנה נשאר), וכל השאר כמו במקור, כולל תוספות.
    /// </summary>
    [Fact]
    public async Task Duplicate_CreatesDraftCopy()
    {
        var s = await SetupAsync();
        var source = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));

        var response = await _admin.PostAsync($"/api/admin/products/{source.Id}/duplicate", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = (await response.Content.ReadFromJsonAsync<AdminProductDto>())!;
        Assert.NotEqual(source.Id, copy.Id);
        Assert.Equal(source.Name + " (עותק)", copy.Name);
        Assert.Equal("Draft", copy.Status);
        Assert.Equal("", copy.Sku);
        Assert.All(copy.Variants, v => Assert.Equal("", v.Sku));
        Assert.Equal([0, null], copy.Variants.Select(v => v.Stock));
        Assert.Equal(source.Variants.Select(v => v.Price), copy.Variants.Select(v => v.Price));
        Assert.Equal(source.Images.Count, copy.Images.Count);
        Assert.Equal("פינוי ספה ישנה", Assert.Single(copy.Addons).Name);
        Assert.NotEqual(source.Addons[0].Id, copy.Addons[0].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PostAsync("/api/admin/products/999999999/duplicate", null)).StatusCode);
    }

    /// <summary>
    /// יומן: יצירה ועדכון נרשמים (מי, מה השתנה); שחזור הגרסה הראשונה מחזיר את השם והמחיר, אבל לא את המלאי והסטטוס;
    /// פעולת Bulk נרשמת בלי גרסה, ושחזור שלה = 422.
    /// </summary>
    [Fact]
    public async Task History_AndRestore()
    {
        var s = await SetupAsync();
        var product = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));
        var response = await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}", UpdateOf(product) with
        {
            Name = $"ספה מעודכנת {_tag}",
            Status = "Hidden",
            Variants = [product.Variants[0] with { Price = 3990, Stock = 9 }, product.Variants[1]],
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AdminProductDto>())!;

        var history = (await _admin.GetFromJsonAsync<List<ProductHistoryEntryDto>>($"/api/admin/products/{product.Id}/history"))!;
        Assert.Equal(["Updated", "Created"], history.Select(h => h.Action));
        Assert.All(history, h => Assert.True(h.CanRestore));
        Assert.Contains(history[0].Changes, c => c.Field == "name" && c.Before == product.Name && c.After == updated.Name);
        Assert.Contains(history[0].Changes, c => c.Field == "variants");

        var restore = await _admin.PostAsJsonAsync($"/api/admin/products/{product.Id}/history/{history[1].Id}/restore",
            new RestoreProductRequest(updated.RowVersion));
        Assert.Equal(HttpStatusCode.OK, restore.StatusCode);
        var restored = (await restore.Content.ReadFromJsonAsync<AdminProductDto>())!;
        Assert.Equal(product.Name, restored.Name);
        Assert.Equal(3290, restored.Variants[0].Price);
        Assert.Equal(9, restored.Variants[0].Stock);
        Assert.Equal("Hidden", restored.Status);

        var bulk = await _admin.PostAsJsonAsync("/api/admin/products/bulk", new BulkProductActionRequest("show",
            [new BulkProductItem(product.Id, restored.RowVersion)], null, null));
        Assert.Equal(HttpStatusCode.OK, bulk.StatusCode);
        history = (await _admin.GetFromJsonAsync<List<ProductHistoryEntryDto>>($"/api/admin/products/{product.Id}/history"))!;
        Assert.Equal(["Bulk.Show", "Restored", "Updated", "Created"], history.Select(h => h.Action));
        Assert.False(history[0].CanRestore);

        var current = await GetAsync(product.Id);
        var noSnapshot = await _admin.PostAsJsonAsync($"/api/admin/products/{product.Id}/history/{history[0].Id}/restore",
            new RestoreProductRequest(current.RowVersion));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, noSnapshot.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PostAsJsonAsync(
            $"/api/admin/products/{product.Id}/history/999999999/restore", new RestoreProductRequest(current.RowVersion))).StatusCode);
    }

    /// <summary>מחיקה מהטופס: RowVersion ישן = 409, ואחר כך 204 והמוצר כבר לא נמצא.</summary>
    [Fact]
    public async Task Delete_WithRowVersion()
    {
        var s = await SetupAsync();
        var product = await PostAsync<AdminProductDto>("/api/admin/products", Full(s));
        var updated = (await (await _admin.PutAsJsonAsync($"/api/admin/products/{product.Id}",
            UpdateOf(product) with { Name = $"לפני מחיקה {_tag}" })).Content.ReadFromJsonAsync<AdminProductDto>())!;

        var stale = await _admin.DeleteAsync($"/api/admin/products/{product.Id}?rowVersion={Uri.EscapeDataString(product.RowVersion)}");
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var deleted = await _admin.DeleteAsync($"/api/admin/products/{product.Id}?rowVersion={Uri.EscapeDataString(updated.RowVersion)}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/products/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/products/{product.Id}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.DeleteAsync($"/api/admin/products/{product.Id}")).StatusCode);
    }

    /// <summary>
    /// המאפיינים של הקטגוריה נאכפים: ערך שלא שייך, מאפיין מידע כווריאציה, וחומר (חובה) חסר בפרסום = 422 על השדה.
    /// קלט לא תקין (בלי שם, מחיר מבצע גבוה מהמחיר, שתי תמונות ראשיות) = 400.
    /// </summary>
    [Fact]
    public async Task CategoryAttributes_AndValidation()
    {
        var s = await SetupAsync();
        var full = Full(s);

        // יצירה שמצפה ל-422, ומחזירה את השדה שהשגיאה מצביעה עליו.
        async Task<string> InvalidAsync(SaveProductRequest request)
        {
            var response = await _admin.PostAsJsonAsync("/api/admin/products", request);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            return await ErrorFieldAsync(response);
        }

        Assert.Equal("Variants[0].Options", await InvalidAsync(full with
        {
            Variants = [full.Variants![0] with { Options = [new VariantOptionData(s.Color.Id, s.Material.Options[0].Id)] }],
        }));
        Assert.Equal("Variants[0].Options", await InvalidAsync(full with
        {
            Variants = [full.Variants![0] with { Options = [new VariantOptionData(s.Material.Id, s.Material.Options[0].Id)] }],
        }));
        Assert.Equal("Attributes", await InvalidAsync(full with { Attributes = [] }));
        Assert.Equal("CategoryIds", await InvalidAsync(full with { CategoryIds = [999999999] }));

        foreach (var bad in new[]
        {
            full with { Name = " " },
            full with { Variants = [full.Variants![0] with { SalePrice = 5000 }] },
            full with { Images = [full.Images![0], full.Images[1] with { IsMain = true }] },
            full with { Status = "Archived" },
            full with { Slug = "ספה" },
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/admin/products", bad)).StatusCode);
        }
    }

    /// <summary>
    /// "צור את כל השילובים": מכפלת הערכים עם מק"ט מוצע; ערך שלא שייך = 400. כתובת מוצעת מהשם, עם סיומת כשהיא תפוסה.
    /// </summary>
    [Fact]
    public async Task VariantCombinations_AndSlugSuggestion()
    {
        var s = await SetupAsync();
        var size = await AttributeAsync("מידה", "Option", "90/190", "140/190");

        var response = await _admin.PostAsJsonAsync("/api/admin/products/variant-combinations", new VariantCombinationsRequest("BR-1",
        [
            new VariantCombinationAttribute(s.Color.Id, [s.Color.Options[0].Id, s.Color.Options[1].Id]),
            new VariantCombinationAttribute(size.Id, size.Options.Select(o => o.Id).ToList()),
        ]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var combinations = (await response.Content.ReadFromJsonAsync<List<VariantCombinationDto>>())!;
        Assert.Equal(4, combinations.Count);
        Assert.Equal("BR-1-AFOR-90190", combinations[0].Sku);
        Assert.Equal(["אפור", "90/190"], combinations[0].Options.Select(o => o.Label));
        Assert.Equal(4, combinations.Select(c => c.Sku).Distinct().Count());

        var wrong = await _admin.PostAsJsonAsync("/api/admin/products/variant-combinations", new VariantCombinationsRequest("BR-1",
            [new VariantCombinationAttribute(s.Color.Id, [size.Options[0].Id])]));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        var name = $"שידה {_tag}";
        var suggestion = (await _admin.GetFromJsonAsync<SlugSuggestionDto>($"/api/admin/products/slug?name={Uri.EscapeDataString(name)}"))!;
        Assert.Equal($"shida-{_tag.ToLowerInvariant()}", suggestion.Slug);
        var created = await PostAsync<AdminProductDto>("/api/admin/products", Full(s, "Draft") with { Name = name, Slug = suggestion.Slug });
        Assert.Equal($"shida-{_tag.ToLowerInvariant()}-2",
            (await _admin.GetFromJsonAsync<SlugSuggestionDto>($"/api/admin/products/slug?name={Uri.EscapeDataString(name)}"))!.Slug);
        Assert.Equal(created.Slug,
            (await _admin.GetFromJsonAsync<SlugSuggestionDto>(
                $"/api/admin/products/slug?name={Uri.EscapeDataString(name)}&excludeId={created.Id}"))!.Slug);
    }

    /// <summary>אורח 401 ולקוח 403.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/products/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/products/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsync("/api/admin/products/1/duplicate", null)).StatusCode);
    }
}
