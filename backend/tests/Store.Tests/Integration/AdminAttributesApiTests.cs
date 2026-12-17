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
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>
/// בדיקות ספריית המאפיינים (T-49, F03, F07, F27, D37) מול API ומסד אמיתיים: יצירה עם ערכים וקוד אוטומטי, עדכון ערכים,
/// הסתרה במקום מחיקה של מה שבשימוש, נעילת הסוג, שיוך לקטגוריה עם ירושה ומעבר לאב, טופס המוצר, 409 והרשאות.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminAttributesApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private HttpClient _admin = null!;
    private string _tag = "";

    /// <summary>קטלוג לדוגמה אם המסד ריק, דפדפן מנהלת, ותגית ייחודית לשמות של הבדיקה.</summary>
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
        _tag = Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>בקשה למאפיין מסוג בחירה עם הערכים שנשלחו.</summary>
    private SaveAttributeRequest OptionRequest(string name, params SaveAttributeOptionRequest[] options) =>
        new($"{name} {_tag}", null, "Option", null, true, options, null);

    /// <summary>ערך חדש עם צבע.</summary>
    private static SaveAttributeOptionRequest Value(string label, string? hex = null, int? id = null, bool isActive = true) =>
        new(id, label, hex, null, isActive);

    /// <summary>יוצר מאפיין דרך ה-API.</summary>
    private async Task<AdminAttributeDto> CreateAsync(SaveAttributeRequest request)
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/attributes", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdminAttributeDto>())!;
    }

    /// <summary>מאפיין לפי מזהה, דרך ה-API.</summary>
    private async Task<AdminAttributeDto> GetAsync(int id) =>
        (await _admin.GetFromJsonAsync<AdminAttributeDto>($"/api/admin/attributes/{id}"))!;

    /// <summary>בקשת עדכון מהמצב הנוכחי, עם הערכים כפי שהם (אפשר לשנות אחר כך עם with).</summary>
    private static SaveAttributeRequest UpdateOf(AdminAttributeDto a) => new(a.Name, null, a.DataType, a.Unit, a.IsActive,
        a.Options.Select(o => new SaveAttributeOptionRequest(o.Id, o.Label, o.HexColor, o.SwatchUrl, o.IsActive)).ToList(),
        a.RowVersion);

    /// <summary>שמירת עדכון.</summary>
    private Task<HttpResponseMessage> PutAsync(int id, SaveAttributeRequest request) =>
        _admin.PutAsJsonAsync($"/api/admin/attributes/{id}", request);

    /// <summary>מוצר מהקטלוג משתמש בערך (שורה ישירה במסד).</summary>
    private async Task UseInProductAsync(int attributeId, int optionId)
    {
        await using var db = fixture.CreateDbContext();
        var productId = await db.Products.OrderBy(p => p.Id).Select(p => p.Id).FirstAsync();
        db.ProductAttributeValues.Add(new ProductAttributeValue { ProductId = productId, AttributeId = attributeId, OptionId = optionId });
        await db.SaveChangesAsync();
    }

    /// <summary>יוצר קטגוריה דרך ה-API.</summary>
    private async Task<AdminCategoryDto> CategoryAsync(string slug, int? parentId = null)
    {
        var response = await _admin.PostAsJsonAsync("/api/admin/categories",
            new SaveCategoryRequest(parentId, $"קטגוריה {slug}", $"{slug}-{_tag}", null, null, null, true, true, null, null, null, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdminCategoryDto>())!;
    }

    /// <summary>המאפיינים של קטגוריה דרך ה-API.</summary>
    private async Task<CategoryAttributesDto> BindingsAsync(int categoryId) =>
        (await _admin.GetFromJsonAsync<CategoryAttributesDto>($"/api/admin/categories/{categoryId}/attributes"))!;

    /// <summary>שמירת המאפיינים של קטגוריה עם ה-RowVersion העדכני.</summary>
    private async Task<HttpResponseMessage> BindAsync(int categoryId, params CategoryBindingRequest[] bindings) =>
        await _admin.PutAsJsonAsync($"/api/admin/categories/{categoryId}/attributes",
            new UpdateCategoryAttributesRequest(bindings, (await BindingsAsync(categoryId)).RowVersion));

    /// <summary>שיוך עם ערכי ברירת מחדל.</summary>
    private static CategoryBindingRequest Binding(int attributeId, string usage = "Info", bool filter = false, bool required = false) =>
        new(attributeId, required, filter, usage, true);

    /// <summary>
    /// יצירה: ערכים לפי הסדר עם צבע או תמונה; בלי קוד מתקבל "a" ואחריו המזהה; קוד שנבחר נשמר, וקוד תפוס 422. קלט לא תקין
    /// (יחידה לבחירה, צבע וגם תמונה, ערכים כפולים, בחירה בלי ערכים, קוד בעברית) 400.
    /// </summary>
    [Fact]
    public async Task Create_WithOptionsAndCodes()
    {
        var created = await CreateAsync(OptionRequest("צבע ריפוד", Value("ירוק בקבוק", "#1F4D3A"),
            new SaveAttributeOptionRequest(null, "קטיפה Soft 510", null, "https://cdn.example.com/soft510.jpg", true)));
        Assert.Equal($"a{created.Id}", created.Code);
        Assert.Equal(["ירוק בקבוק", "קטיפה Soft 510"], created.Options.Select(o => o.Label));
        Assert.False(created.TypeLocked);

        var code = $"seats_{_tag}";
        var custom = await CreateAsync(new SaveAttributeRequest($"מושבים {_tag}", code, "Number", "מושבים", true, null, null));
        Assert.Equal((code, "Number", "מושבים"), (custom.Code, custom.DataType, custom.Unit));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.PostAsJsonAsync("/api/admin/attributes",
            new SaveAttributeRequest("אחר", code, "Boolean", null, true, null, null))).StatusCode);

        foreach (var bad in new[]
                 {
                     OptionRequest("יחידה") with { Unit = "ס\"מ", Options = [Value("א")] },
                     OptionRequest("שניהם", new SaveAttributeOptionRequest(null, "א", "#000000", "https://cdn.example.com/a.jpg", true)),
                     OptionRequest("כפול", Value("אפור"), Value(" אפור ")),
                     OptionRequest("ריק"),
                     OptionRequest("קוד") with { Code = "קוד", Options = [Value("א")] },
                     OptionRequest("סוג") with { DataType = "Color", Options = [Value("א")] },
                     new SaveAttributeRequest("מספר", null, "Number", null, true, [Value("א")], null),
                 })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/admin/attributes", bad)).StatusCode);
        }
    }

    /// <summary>
    /// עדכון ערכים: שינוי שם וסדר, הוספה, ומחיקה של ערך שלא בשימוש. ערך בשימוש לא נמחק (422) אבל אפשר להסתיר אותו.
    /// הסוג נעול כשיש מוצרים, חוץ מבחירה אחת לכמה ערכים. RowVersion ישן 409 עם המצב העדכני.
    /// </summary>
    [Fact]
    public async Task Update_OptionsTypeLockAndConflict()
    {
        var attribute = await CreateAsync(OptionRequest("סוג בד", Value("קטיפה"), Value("פשתן"), Value("עור")));
        var (velvet, linen, leather) = (attribute.Options[0], attribute.Options[1], attribute.Options[2]);
        await UseInProductAsync(attribute.Id, velvet.Id);

        var response = await PutAsync(attribute.Id, UpdateOf(attribute) with
        {
            Options = [Value("פשתן טבעי", id: linen.Id), Value("קטיפה", id: velvet.Id), Value("דמוי עור")],
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AdminAttributeDto>())!;
        Assert.Equal(["פשתן טבעי", "קטיפה", "דמוי עור"], updated.Options.Select(o => o.Label));
        Assert.DoesNotContain(updated.Options, o => o.Id == leather.Id);
        Assert.Equal(1, updated.Options.Single(o => o.Id == velvet.Id).ProductCount);
        Assert.True((await GetAsync(attribute.Id)).TypeLocked);

        var current = await GetAsync(attribute.Id);
        var removeUsed = await PutAsync(attribute.Id, UpdateOf(current) with
        {
            Options = current.Options.Where(o => o.Id != velvet.Id)
                .Select(o => new SaveAttributeOptionRequest(o.Id, o.Label, null, null, true)).ToList(),
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, removeUsed.StatusCode);
        Assert.Contains("קטיפה", await removeUsed.Content.ReadAsStringAsync());

        var hidden = await PutAsync(attribute.Id, UpdateOf(current) with
        {
            Options = current.Options.Select(o => new SaveAttributeOptionRequest(o.Id, o.Label, null, null, o.Id != velvet.Id)).ToList(),
        });
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        current = (await hidden.Content.ReadFromJsonAsync<AdminAttributeDto>())!;
        Assert.False(current.Options.Single(o => o.Id == velvet.Id).IsActive);

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await PutAsync(attribute.Id, UpdateOf(current) with { DataType = "Text", Options = [] })).StatusCode);
        var multi = await PutAsync(attribute.Id, UpdateOf(current) with { DataType = "MultiOption" });
        Assert.Equal(HttpStatusCode.OK, multi.StatusCode);

        var stale = await PutAsync(attribute.Id, UpdateOf(current) with { Name = "שם אחר" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        Assert.Equal("MultiOption", problem.RootElement.GetProperty("current").GetProperty("dataType").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(attribute.Id, UpdateOf(current) with { RowVersion = null })).StatusCode);
    }

    /// <summary>מאפיין בשימוש לא נמחק (422); מאפיין שרק משויך לקטגוריה נמחק עם השיוך (204).</summary>
    [Fact]
    public async Task Delete_OnlyWhenUnused()
    {
        var used = await CreateAsync(OptionRequest("בשימוש", Value("א")));
        await UseInProductAsync(used.Id, used.Options[0].Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await _admin.DeleteAsync(
            $"/api/admin/attributes/{used.Id}?rowVersion={Uri.EscapeDataString(used.RowVersion)}")).StatusCode);

        var unused = await CreateAsync(new SaveAttributeRequest($"ארגז {_tag}", null, "Boolean", null, true, null, null));
        var category = await CategoryAsync("del");
        Assert.Equal(HttpStatusCode.OK, (await BindAsync(category.Id, Binding(unused.Id, filter: true))).StatusCode);
        Assert.Equal([category.Id], (await GetAsync(unused.Id)).Categories.Select(c => c.Id));
        var fresh = await GetAsync(unused.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync(
            $"/api/admin/attributes/{unused.Id}?rowVersion={Uri.EscapeDataString(fresh.RowVersion)}")).StatusCode);
        Assert.Empty((await BindingsAsync(category.Id)).Own);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/attributes/{unused.Id}")).StatusCode);
    }

    /// <summary>
    /// שיוך: תת-קטגוריה רואה את מאפייני האב בירושה ולא יכולה לשייך אותם שוב (422). שיוך לאב מוחק את אותו מאפיין
    /// מתתי-הקטגוריות (D37). טקסט לא יכול להיות מסנן, ובחירה מרובה לא יכולה להשפיע על מחיר (422). מאפיין מוסתר לא נוסף.
    /// RowVersion ישן 409.
    /// </summary>
    [Fact]
    public async Task CategoryBindings_InheritanceAndRules()
    {
        var color = await CreateAsync(OptionRequest("צבע", Value("אפור", "#808080"), Value("בז'", "#D8C8A8")));
        var note = await CreateAsync(new SaveAttributeRequest($"הערה {_tag}", null, "Text", null, true, null, null));
        var suits = await CreateAsync(new SaveAttributeRequest($"מתאים ל {_tag}", null, "MultiOption", null, true, [Value("סלון")], null));
        var hiddenAttr = await CreateAsync(new SaveAttributeRequest($"מוסתר {_tag}", null, "Boolean", null, false, null, null));

        var root = await CategoryAsync("living");
        var sofas = await CategoryAsync("sofas", root.Id);
        var corner = await CategoryAsync("corner", sofas.Id);

        Assert.Equal(HttpStatusCode.OK, (await BindAsync(sofas.Id, Binding(color.Id, "Variant", filter: true, required: true))).StatusCode);
        var inherited = Assert.Single((await BindingsAsync(corner.Id)).Inherited);
        Assert.Equal((color.Id, sofas.Id, "Variant", true), (inherited.AttributeId, inherited.FromCategoryId, inherited.Usage, inherited.IsRequired));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(corner.Id, Binding(color.Id))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await BindAsync(root.Id, Binding(color.Id, filter: true))).StatusCode);
        Assert.Empty((await BindingsAsync(sofas.Id)).Own);
        Assert.Equal(root.Id, Assert.Single((await BindingsAsync(corner.Id)).Inherited).FromCategoryId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(sofas.Id, Binding(note.Id, filter: true))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(sofas.Id, Binding(suits.Id, "PriceOption"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(sofas.Id, Binding(hiddenAttr.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(sofas.Id, Binding(int.MaxValue))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await BindAsync(sofas.Id, Binding(note.Id), Binding(note.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await BindAsync(sofas.Id, Binding(note.Id, "Color"))).StatusCode);

        var loaded = await BindingsAsync(sofas.Id);
        Assert.Equal(HttpStatusCode.OK, (await BindAsync(sofas.Id, Binding(note.Id), Binding(suits.Id, filter: true))).StatusCode);
        Assert.Equal([note.Id, suits.Id], (await BindingsAsync(sofas.Id)).Own.Select(b => b.AttributeId));
        var stale = await _admin.PutAsJsonAsync($"/api/admin/categories/{sofas.Id}/attributes",
            new UpdateCategoryAttributesRequest([Binding(note.Id)], loaded.RowVersion));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/admin/categories/{int.MaxValue}/attributes")).StatusCode);
    }

    /// <summary>
    /// טופס המוצר: המאפיינים מהשורש עד הקטגוריה לפי הסדר, עם הערכים (כולל מוסתרים, מסומנים). מאפיין מוסתר מגיע מסומן,
    /// כדי שהשמירה לא תמחק את הערך במוצרים שכבר יש להם.
    /// בשתי קטגוריות, הראשונה קובעת את ההגדרות והשנייה מוסיפה מה שחסר. קטגוריה שלא קיימת 404, ובלי קטגוריה 400.
    /// </summary>
    [Fact]
    public async Task ProductForm_FollowsCategories()
    {
        var brand = await CreateAsync(OptionRequest("מותג", Value("א"), Value("ב", isActive: false)));
        var seats = await CreateAsync(new SaveAttributeRequest($"מושבים {_tag}", null, "Number", "מושבים", true, null, null));
        var bed = await CreateAsync(new SaveAttributeRequest($"נפתחת {_tag}", null, "Boolean", null, true, null, null));
        var gone = await CreateAsync(new SaveAttributeRequest($"ישן {_tag}", null, "Boolean", null, true, null, null));

        var root = await CategoryAsync("form-root");
        var sofas = await CategoryAsync("form-sofas", root.Id);
        var beds = await CategoryAsync("form-beds");
        await BindAsync(root.Id, Binding(brand.Id));
        await BindAsync(sofas.Id, Binding(seats.Id, required: true), Binding(gone.Id));
        await BindAsync(beds.Id, Binding(bed.Id), Binding(seats.Id, required: false, filter: true));
        var hide = await GetAsync(gone.Id);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(gone.Id, UpdateOf(hide) with { IsActive = false })).StatusCode);

        var form = (await _admin.GetFromJsonAsync<ProductFormDto>(
            $"/api/admin/attributes/product-form?categoryId={sofas.Id}&categoryId={beds.Id}"))!;
        Assert.Equal([brand.Id, seats.Id, gone.Id, bed.Id], form.Attributes.Select(a => a.AttributeId));
        Assert.Equal([true, true, false, true], form.Attributes.Select(a => a.IsActive));
        var seatsField = form.Attributes.Single(a => a.AttributeId == seats.Id);
        Assert.Equal((true, false, sofas.Id), (seatsField.IsRequired, seatsField.IsFilter, seatsField.FromCategoryId));
        Assert.Equal(root.Id, form.Attributes[0].FromCategoryId);
        Assert.Equal([true, false], form.Attributes[0].Options.Select(o => o.IsActive));

        Assert.Equal(HttpStatusCode.NotFound,
            (await _admin.GetAsync($"/api/admin/attributes/product-form?categoryId={int.MaxValue}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/admin/attributes/product-form")).StatusCode);
    }

    /// <summary>וריאציה ואפשרות מחיר במוצר הראשון בקטלוג, לפי הערך הראשון של המאפיין. מחזיר את מזהה המוצר.</summary>
    private async Task<int> UseAsVariantAndPriceOptionAsync(AdminAttributeDto attribute)
    {
        await using var db = fixture.CreateDbContext();
        var variant = await db.ProductVariants.OrderBy(v => v.Id).Select(v => new { v.Id, v.ProductId }).FirstAsync();
        db.VariantAttributeValues.Add(new VariantAttributeValue
        {
            VariantId = variant.Id, AttributeId = attribute.Id, OptionId = attribute.Options[0].Id,
        });
        db.ProductPriceOptions.Add(new ProductPriceOption
        {
            ProductId = variant.ProductId, AttributeId = attribute.Id, OptionId = attribute.Options[0].Id, PriceDelta = 100,
        });
        await db.SaveChangesAsync();
        return variant.ProductId;
    }

    /// <summary>
    /// מאפיין שמוצר משתמש בו כווריאציה ואפשרות מחיר: הרשימה סופרת את המוצר פעם אחת ואת הקטגוריה; אי אפשר להפוך אותו
    /// לבחירה מרובה (D17); ושיוך לאב כמידע בלבד, שהיה מבטל את הווריאציה בתת-הקטגוריה, נחסם (422).
    /// </summary>
    [Fact]
    public async Task PriceUsage_ProtectsVariants()
    {
        var color = await CreateAsync(OptionRequest("צבע וריאציה", Value("אפור"), Value("כחול")));
        var root = await CategoryAsync("var-root");
        var leaf = await CategoryAsync("var-leaf", root.Id);
        Assert.Equal(HttpStatusCode.OK, (await BindAsync(leaf.Id, Binding(color.Id, "Variant"))).StatusCode);
        var productId = await UseAsVariantAndPriceOptionAsync(color);
        await using (var db = fixture.CreateDbContext())
        {
            db.ProductCategories.Add(new ProductCategory { CategoryId = leaf.Id, ProductId = productId });
            await db.SaveChangesAsync();
        }

        var listed = (await _admin.GetFromJsonAsync<List<AdminAttributeListItemDto>>("/api/admin/attributes"))!
            .Single(a => a.Id == color.Id);
        Assert.Equal((2, 1, 1), (listed.OptionCount, listed.CategoryCount, listed.ProductCount));

        var current = await GetAsync(color.Id);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await PutAsync(color.Id, UpdateOf(current) with { DataType = "MultiOption" })).StatusCode);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(root.Id, Binding(color.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(leaf.Id, Binding(color.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await BindAsync(leaf.Id)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await BindAsync(root.Id, Binding(color.Id, "Variant"))).StatusCode);
        Assert.Empty((await BindingsAsync(leaf.Id)).Own);
    }

    /// <summary>
    /// החלפת שמות בין שני ערכים, וערך חדש בשם של ערך שנמחק, נשמרים (בלי כפילות זמנית באינדקס). בלי isActive נוצר מאפיין
    /// פעיל, ובעדכון בלי isActive ההסתרה לא משתנה. קוד בצורה a ומספר שמור לקודים אוטומטיים (400).
    /// </summary>
    [Fact]
    public async Task Update_SwapsLabelsAndKeepsDefaults()
    {
        var created = await CreateAsync(new SaveAttributeRequest($"החלפה {_tag}", null, "Option", null, null,
            [new(null, "אפור", null, null, null), new(null, "בז'", null, null, null), new(null, "שחור", null, null, null)], null));
        Assert.True(created.IsActive);
        Assert.All(created.Options, o => Assert.True(o.IsActive));
        var (gray, beige, black) = (created.Options[0], created.Options[1], created.Options[2]);

        var response = await PutAsync(created.Id, new SaveAttributeRequest(created.Name, null, "Option", null, null,
            [new(gray.Id, "בז'", null, null, null), new(beige.Id, "אפור", null, null, null), new(null, "שחור", null, null, null)],
            created.RowVersion));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AdminAttributeDto>())!;
        Assert.Equal(["בז'", "אפור", "שחור"], updated.Options.Select(o => o.Label));
        Assert.Equal(gray.Id, updated.Options[0].Id);
        Assert.DoesNotContain(updated.Options, o => o.Id == black.Id);
        Assert.True(updated.IsActive);

        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.PostAsJsonAsync("/api/admin/attributes",
            new SaveAttributeRequest($"שמור {_tag}", "a123", "Boolean", null, true, null, null))).StatusCode);
    }

    /// <summary>אורח 401 ולקוח 403.</summary>
    [Fact]
    public async Task NonAdmin_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        using var customer = fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        (await customer.PostAsJsonAsync("/api/account/register", new Store.BL.Dtos.Account.RegisterRequest(
            "לקוח", $"user-{Guid.NewGuid():N}@example.com", "Secret123", null, FakeTurnstileVerifier.PassToken))).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/admin/attributes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/attributes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/categories/1/attributes")).StatusCode);
    }
}
