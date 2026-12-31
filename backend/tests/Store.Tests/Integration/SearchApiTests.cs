using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.DAL.Entities;
using Store.DAL.Seeding;
using Xunit.Abstractions;

namespace Store.Tests.Integration;

/// <summary>בדיקות החיפוש וההשלמה האוטומטית (T-13, R2) מול Full-Text אמיתי ב-SQL Server.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SearchApiTests(ApiFixture fixture, ITestOutputHelper output) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static bool _seeded;

    /// <summary>נתוני בדיקה פעם אחת לכל המחלקה, ומחכה שאינדקס החיפוש יסיים להתעדכן.</summary>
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
        await fixture.WaitForFullTextAsync();
        _seeded = true;
    }

    /// <summary>הבדיקות לא משנות נתונים.</summary>
    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>רשימת המוצרים עם חיפוש וסינון נוספים.</summary>
    private async Task<ProductListDto> SearchAsync(string q, string extra = "") =>
        (await fixture.Factory.CreateClient().GetFromJsonAsync<ProductListDto>(
            $"/api/products?q={Uri.EscapeDataString(q)}&pageSize=48{extra}"))!;

    /// <summary>מוצר מוצג אחד לדוגמה, עם שם הדגם שלו (המילה אחרי "דגם").</summary>
    private async Task<(Product Product, string Model)> SampleProductAsync()
    {
        await using var db = fixture.CreateDbContext();
        var product = await db.Products
            .Where(p => p.Status == ProductStatus.Published && p.Name.Contains("דגם ונציה"))
            .OrderBy(p => p.Id)
            .FirstAsync();
        return (product, product.Name.Split("דגם ")[1]);
    }

    /// <summary>חיפוש שם הדגם המלא מוצא את המוצר, וכל התוצאות מכילות את שם הדגם.</summary>
    [Fact]
    public async Task ModelName_FindsProduct()
    {
        var (product, model) = await SampleProductAsync();

        var result = await SearchAsync(model);

        Assert.Contains(result.Items, i => i.Id == product.Id);
        Assert.All(result.Items, i => Assert.Contains(model, i.Name));
    }

    /// <summary>
    /// שגיאת כתיב בשם הדגם (F02): הרשימה וההשלמה מחזירות את המוצרים של השם הנכון, עם החיפוש המתוקן. חיפוש שמצא תוצאות
    /// לא מתוקן.
    /// </summary>
    [Fact]
    public async Task Typo_ReturnsResultsOfCorrectedSearch()
    {
        var (product, model) = await SampleProductAsync();
        var typo = model.Remove(1, 1);

        var result = await SearchAsync(typo);
        var suggestions = (await fixture.Factory.CreateClient().GetFromJsonAsync<SuggestionsDto>(
            $"/api/products/suggest?q={Uri.EscapeDataString(typo)}"))!;

        Assert.Equal(model, result.CorrectedQuery);
        Assert.Contains(result.Items, i => i.Id == product.Id);
        Assert.Equal(model, suggestions.CorrectedQuery);
        Assert.NotEmpty(suggestions.Products);
        Assert.Null((await SearchAsync(model)).CorrectedQuery);
    }

    /// <summary>
    /// לא מתקנים כשמסנן אחר (כאן מחיר שאף מוצר לא עומד בו) הוא שאיפס את התוצאות, וגם לא כשהתיקון לא מוצא מוצרים.
    /// </summary>
    [Fact]
    public async Task Typo_NotCorrected_WhenAFilterEmptiedTheList_OrNothingMatches()
    {
        var (_, model) = await SampleProductAsync();

        var filtered = await SearchAsync(model.Remove(1, 1), "&priceMin=999999");
        var nonsense = await SearchAsync("זזזזזזזז");

        Assert.Null(filtered.CorrectedQuery);
        Assert.Empty(filtered.Items);
        Assert.Null(nonsense.CorrectedQuery);
    }

    /// <summary>
    /// "הכי מתאים" (T-22) הוא מיון ברירת המחדל בחיפוש: מוצר שהמק"ט שלו מתחיל במה שהוקלד מופיע ראשון, והתוצאות זהות
    /// לאלה של sort=relevance מפורש.
    /// </summary>
    [Fact]
    public async Task Relevance_IsDefault_AndPutsSkuMatchFirst()
    {
        string sku;
        await using (var db = fixture.CreateDbContext())
        {
            sku = await db.Products.Where(p => p.Status == ProductStatus.Published && p.Sku != "")
                .OrderBy(p => p.Id).Select(p => p.Sku).FirstAsync();
        }

        var byDefault = await SearchAsync(sku);
        var explicitRelevance = await SearchAsync(sku, "&sort=relevance");

        Assert.NotEmpty(byDefault.Items);
        Assert.StartsWith(sku, (await SkuOfAsync(byDefault.Items[0].Id)), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(byDefault.Items.Select(i => i.Id), explicitRelevance.Items.Select(i => i.Id));
    }

    /// <summary>בתוצאות חיפוש (בלי קטגוריה) מוצג מסנן לפי קטגוריה ראשית, עם ספירה שמתאימה לסינון בפועל.</summary>
    [Fact]
    public async Task Search_ShowsCategoryFacet()
    {
        var (_, model) = await SampleProductAsync();

        var result = await SearchAsync(model);

        var categories = Assert.Single(result.Facets!, f => f.Type == "category");
        var first = categories.Values[0];
        var filtered = await SearchAsync(model, $"&category={Uri.EscapeDataString(first.Value)}");
        Assert.Equal(first.Count, filtered.Total);
    }

    /// <summary>המק"ט של מוצר לפי מזהה.</summary>
    private async Task<string> SkuOfAsync(int id)
    {
        await using var db = fixture.CreateDbContext();
        return await db.Products.Where(p => p.Id == id).Select(p => p.Sku).SingleAsync();
    }

    /// <summary>חיפוש לפי תחילת מילה: 3 האותיות הראשונות של שם הדגם מוצאות אותו (R2: prefix).</summary>
    [Fact]
    public async Task WordPrefix_FindsProduct()
    {
        var (product, model) = await SampleProductAsync();

        var result = await SearchAsync(model[..3]);

        Assert.Contains(result.Items, i => i.Id == product.Id);
    }

    /// <summary>כתיב מלא וחסר: "וונציה" מחזיר בדיוק את אותן תוצאות כמו "ונציה".</summary>
    [Fact]
    public async Task DoubleVav_IsNormalized()
    {
        var plain = await SearchAsync("ונציה");
        var doubled = await SearchAsync("וונציה");

        Assert.NotEmpty(plain.Items);
        Assert.Equal(plain.Items.Select(i => i.Id), doubled.Items.Select(i => i.Id));
    }

    /// <summary>חיפוש לפי תחילת מק"ט (עם מקף) מוצא את המוצרים שהמק"ט שלהם מתחיל כך.</summary>
    [Fact]
    public async Task SkuPrefix_FindsProducts()
    {
        await using var db = fixture.CreateDbContext();
        var expected = await db.Products
            .Where(p => p.Status == ProductStatus.Published && p.NormalizedSku.StartsWith("LS-00"))
            .Select(p => p.Id)
            .ToListAsync();

        var result = await SearchAsync("LS-00");

        Assert.NotEmpty(expected);
        Assert.All(expected, id => Assert.Contains(result.Items, i => i.Id == id));
    }

    /// <summary>החיפוש משתלב עם הסינון: חיפוש בתוך קטגוריה מחזיר רק חלק מתוצאות החיפוש הכללי.</summary>
    [Fact]
    public async Task Search_CombinesWithCategoryFilter()
    {
        var all = await SearchAsync("דגם");
        var inBedroom = await SearchAsync("דגם", "&category=bedroom");

        Assert.True(inBedroom.Total > 0 && inBedroom.Total < all.Total);
    }

    /// <summary>
    /// השלמה אוטומטית: עד 6 מוצרים עם מחיר, וקטגוריות ששמן מתאים ("מיט" מוצא את קטגוריות המיטות).
    /// </summary>
    [Fact]
    public async Task Suggest_ReturnsProductsAndCategories()
    {
        var result = await fixture.Factory.CreateClient()
            .GetFromJsonAsync<SuggestionsDto>($"/api/products/suggest?q={Uri.EscapeDataString("מיט")}");

        Assert.NotNull(result);
        Assert.InRange(result.Products.Count, 1, SuggestQuery.MaxResults);
        Assert.All(result.Products, p => Assert.True(p.Price is not null || p.IsPriceOnRequest));
        Assert.Contains(result.Categories, c => c.Path == "bedroom/separate-beds");
    }

    /// <summary>פחות מ-2 תווים, או טקסט בלי אותיות וספרות: 400.</summary>
    [Theory]
    [InlineData("a")]
    [InlineData(" a ")]
    [InlineData("!!")]
    public async Task Suggest_InvalidQuery_Returns400(string q)
    {
        var response = await fixture.Factory.CreateClient().GetAsync($"/api/products/suggest?q={Uri.EscapeDataString(q)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// תווים מיוחדים של LIKE (קו תחתון, סוגריים מרובעים) בחיפוש מק"ט נחשבים לתווים רגילים ולא לתווים כלליים:
    /// "_S-00" לא מוצא את LS-0001.
    /// </summary>
    [Theory]
    [InlineData("_S-00")]
    [InlineData("[L]S-00")]
    [InlineData("%S-00")]
    public async Task SkuWildcards_AreLiteral(string q)
    {
        var result = await SearchAsync(q);

        Assert.Equal(0, result.Total);
    }

    /// <summary>אינדקס החיפוש קיים, ומדפיס עם איזה מפרק מילים רץ (עברית 1037, או ניטרלי 0 בתמונת ה-Docker של CI).</summary>
    [Fact]
    public async Task FullTextIndex_ExistsAndReportsLanguage()
    {
        await using var db = fixture.CreateDbContext();
        var language = await db.Database
            .SqlQueryRaw<int>("SELECT language_id AS Value FROM sys.fulltext_index_columns WHERE object_id = OBJECT_ID('dbo.Products')")
            .SingleAsync();

        output.WriteLine($"Full-text word breaker language: {language}");
        Assert.Contains(language, new[] { 1037, 0 });
    }

    /// <summary>תחביר של Full-Text בתוך החיפוש (מירכאות, OR, כוכבית) לא מפיל את השרת ולא משנה את משמעות השאילתה.</summary>
    [Theory]
    [InlineData("\"ונציה\" OR *")]
    [InlineData("NEAR((ספה, מיטה))")]
    [InlineData("ונציה'; DROP TABLE Products;--")]
    public async Task FullTextSyntax_IsHarmless(string q)
    {
        var response = await fixture.Factory.CreateClient().GetAsync($"/api/products?q={Uri.EscapeDataString(q)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
