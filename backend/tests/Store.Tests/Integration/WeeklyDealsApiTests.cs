using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Caching;
using Store.BL.Dtos.Catalog;
using Store.BL.Dtos.Products;
using Store.BL.Mapping;
using Store.BL.Services.Catalog;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>"מבצעי השבוע" בדף הבית (T-26, D54): קודם המוצרים שהמנהלת סימנה, ואחריהם מוצרים במבצע.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class WeeklyDealsApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private static readonly SeedOptions Small = new() { ProductCount = 340, OrderCount = 50, LeadCount = 10 };
    private static bool _seeded;

    /// <summary>נתוני בדיקה ו-Cache נקי, פעם אחת לפני הבדיקה הראשונה במחלקה.</summary>
    public async Task InitializeAsync()
    {
        if (!_seeded)
        {
            await using var db = fixture.CreateDbContext();
            await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
            _seeded = true;
        }

        InvalidateCache();
    }

    /// <summary>מוריד כל סימון "מבצע השבוע" שבדיקה השאירה.</summary>
    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateDbContext();
        await db.Products.Where(p => (p.Labels & ProductLabels.WeeklyDeal) != 0)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Labels, p => p.Labels & ~ProductLabels.WeeklyDeal));
        InvalidateCache();
    }

    /// <summary>מנקה את ה-Cache, כדי שהקריאה הבאה תראה את מה שבמסד.</summary>
    private void InvalidateCache() => fixture.Factory.Services.GetRequiredService<ICatalogCache>().Invalidate();

    /// <summary>"מבצעי השבוע" מה-API.</summary>
    private async Task<List<ProductCardDto>> GetDealsAsync() =>
        (await fixture.Factory.CreateClient().GetFromJsonAsync<List<ProductCardDto>>("/api/home/deals"))!;

    /// <summary>בלי סימונים: 8 מוצרים במבצע, הנמכרים ביותר קודם.</summary>
    [Fact]
    public async Task WithoutMarks_ReturnsBestSellingSaleProducts()
    {
        var deals = await GetDealsAsync();

        Assert.Equal(CatalogQueryService.WeeklyDealsCount, deals.Count);
        Assert.All(deals, d => Assert.True(d.IsOnSale));
        await using var db = fixture.CreateDbContext();
        var ids = deals.Select(d => d.Id).ToList();
        var sales = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.SalesCount);
        var inOrder = ids.Select(id => sales[id]).ToList();
        Assert.Equal(inOrder.OrderByDescending(s => s), inOrder);
    }

    /// <summary>
    /// מוצרים מסומנים מופיעים ראשונים, גם כשאינם במבצע; השאר מתמלא ממוצרים במבצע בלי כפילויות, עד 8. מוצר מסומן
    /// שאינו מוצג באתר לא מופיע.
    /// </summary>
    [Fact]
    public async Task MarkedProducts_ComeFirst_ThenSaleProducts()
    {
        var list = (await fixture.Factory.CreateClient()
            .GetFromJsonAsync<ProductListDto>("/api/products?pageSize=48"))!.Items;
        var regular = list.First(p => !p.IsOnSale);
        var onSale = list.First(p => p.IsOnSale);
        int hiddenId;
        await using (var db = fixture.CreateDbContext())
        {
            await db.Products.Where(p => p.Id == regular.Id || p.Id == onSale.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Labels, p => p.Labels | ProductLabels.WeeklyDeal));
            hiddenId = await db.Products.Where(p => p.Status == ProductStatus.Hidden).Select(p => p.Id).FirstAsync();
            await db.Products.Where(p => p.Id == hiddenId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Labels, p => p.Labels | ProductLabels.WeeklyDeal));
        }

        InvalidateCache();
        var deals = await GetDealsAsync();

        Assert.Equal(CatalogQueryService.WeeklyDealsCount, deals.Count);
        Assert.Equal(new[] { regular.Id, onSale.Id }.Order(), deals.Take(2).Select(d => d.Id).Order());
        Assert.All(deals.Skip(2), d => Assert.True(d.IsOnSale));
        Assert.Equal(deals.Count, deals.Select(d => d.Id).Distinct().Count());
        Assert.DoesNotContain(deals, d => d.Id == hiddenId);
        // The mark is for the home page only: it is not a label on the card.
        Assert.All(deals, d => Assert.DoesNotContain("WeeklyDeal", d.Labels));
    }

    /// <summary>
    /// המסלול האמיתי: המנהלת מסמנת "מבצע השבוע" בשמירת המוצר בניהול, והמוצר מופיע ראשון בדף הבית מיד — בלי ניקוי
    /// Cache ידני, כי השמירה מנקה אותו. הסימון חוזר בטופס העריכה.
    /// </summary>
    [Fact]
    public async Task MarkingInTheAdminForm_ShowsTheProductFirstAtOnce()
    {
        var admin = await fixture.CreateAdminClientAsync();
        var before = await GetDealsAsync();
        var target = (await fixture.Factory.CreateClient()
            .GetFromJsonAsync<ProductListDto>("/api/products?pageSize=48"))!.Items
            .First(p => !p.IsOnSale && before.All(d => d.Id != p.Id));
        var product = (await admin.GetFromJsonAsync<AdminProductDto>($"/api/admin/products/{target.Id}"))!;

        var saved = await admin.PutAsJsonAsync($"/api/admin/products/{target.Id}", AdminProductMapping.ToRequest(product) with
        {
            RowVersion = product.RowVersion,
            Variants = product.Variants,
            Labels = [.. product.Labels, "WeeklyDeal"],
        });

        saved.EnsureSuccessStatusCode();
        Assert.Equal(target.Id, (await GetDealsAsync())[0].Id);
        var reloaded = (await admin.GetFromJsonAsync<AdminProductDto>($"/api/admin/products/{target.Id}"))!;
        Assert.Contains("WeeklyDeal", reloaded.Labels);
    }
}
