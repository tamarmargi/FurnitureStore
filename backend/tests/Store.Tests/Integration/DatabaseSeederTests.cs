using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Integration;

/// <summary>בדיקת יצירת נתוני הבדיקה מול SQL Server אמיתי, בכמות קטנה.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class DatabaseSeederTests(ApiFixture fixture)
{
    private static readonly SeedOptions Small = new() { ProductCount = 60, OrderCount = 300, LeadCount = 100 };

    /// <summary>מריץ את ה-Seeder עם הכמות הקטנה.</summary>
    private async Task SeedAsync()
    {
        await using var db = fixture.CreateDbContext();
        await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small, CancellationToken.None);
    }

    /// <summary>
    /// יוצר בדיוק את הכמויות שהתבקשו, והרצה שנייה מחליפה את הנתונים ולא מוסיפה עליהם.
    /// המשתמשים (כולל המנהלת) לא נמחקים.
    /// </summary>
    [Fact]
    public async Task Seed_CreatesRequestedCounts_AndRerunReplacesData()
    {
        await SeedAsync();
        await SeedAsync();

        await using var db = fixture.CreateDbContext();
        Assert.Equal(Small.ProductCount, await db.Products.CountAsync());
        Assert.Equal(Small.OrderCount, await db.Orders.CountAsync());
        Assert.Equal(Small.LeadCount, await db.Leads.CountAsync());
        Assert.Equal(17, await db.Categories.CountAsync(c => !c.Children.Any()));
        Assert.True(await db.Users.AnyAsync(u => u.Email == ApiFixture.AdminEmail));
    }

    /// <summary>
    /// מחוץ ל-Seeder, תאריך יצירה שהגיע מבחוץ לא נשמר: המסד מקבל "עכשיו". כך שכפול מוצר או DTO מהלקוח לא יזייפו תאריך.
    /// </summary>
    [Fact]
    public async Task NormalSave_IgnoresExplicitTimestamps()
    {
        await using var db = fixture.CreateDbContext();
        var category = new Category
        {
            Name = "בדיקת תאריכים",
            Slug = $"timestamps-{Guid.NewGuid():N}",
            CreatedAt = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };

        db.Categories.Add(category);
        await db.SaveChangesAsync();

        Assert.True(category.CreatedAt > DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal(category.CreatedAt, category.UpdatedAt);
        db.Categories.Remove(category);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// "הכי נמכרים" תואם את ההזמנות: SalesCount של כל מוצר הוא סכום היחידות בהזמנות שהגיעו ל"שולמה" (D22),
    /// ומספרי ההזמנה עולים יחד עם התאריך.
    /// </summary>
    [Fact]
    public async Task Seed_SalesCountsMatchOrders()
    {
        await SeedAsync();

        await using var db = fixture.CreateDbContext();
        var expected = await db.OrderItems
            .Where(i => i.Order.PaidAt != null)
            .GroupBy(i => i.ProductId)
            .Select(g => new { ProductId = g.Key, Units = g.Sum(i => i.Quantity) })
            .ToDictionaryAsync(x => x.ProductId!.Value, x => x.Units);
        var actual = await db.Products.Where(p => p.SalesCount > 0).ToDictionaryAsync(p => p.Id, p => p.SalesCount);

        Assert.NotEmpty(actual);
        Assert.Equal(expected.OrderBy(x => x.Key), actual.OrderBy(x => x.Key));
        Assert.True(await db.Products.AnyAsync(p => (p.Labels & ProductLabels.BestSeller) != 0));

        var byNumber = await db.Orders.OrderBy(o => o.OrderNumber).Select(o => o.CreatedAt).ToListAsync();
        Assert.Equal(byNumber.Order(), byNumber);
    }
}
