using Microsoft.EntityFrameworkCore;
using Store.DAL.Search;

namespace Store.DAL.Seeding;

/// <summary>מריץ את המיגרציות שעוד לא הורצו על המסד, ומתקן נתונים נגזרים שמיגרציה לא יכולה לחשב.</summary>
public sealed class DatabaseMigrator(AppDbContext db)
{
    private const int BatchSize = 500;

    /// <summary>מעדכן את מבנה המסד לגרסה האחרונה, ואז את טקסט החיפוש של המוצרים. בטוח להרצה חוזרת.</summary>
    public async Task MigrateAsync(CancellationToken ct)
    {
        await db.Database.MigrateAsync(ct);
        await RefreshSearchTextAsync(ct);
    }

    /// <summary>
    /// מחשב מחדש את SearchText של כל המוצרים עם הנרמול המלא (C#), במנות, ומעדכן רק מה שהשתנה.
    /// המיגרציה AddProductSearch ממלאת שורות קיימות בקירוב בלבד, כי SQL לא יודע לאחד וו/יי או להסיר ניקוד.
    /// </summary>
    private async Task RefreshSearchTextAsync(CancellationToken ct)
    {
        var lastId = 0;
        while (true)
        {
            var batch = await db.Products
                .Where(p => p.Id > lastId)
                .OrderBy(p => p.Id)
                .Select(p => new { p.Id, p.Name, p.Sku, p.ShortLine, p.SearchText })
                .Take(BatchSize)
                .ToListAsync(ct);
            if (batch.Count == 0)
            {
                return;
            }

            foreach (var product in batch)
            {
                var expected = SearchTextNormalizer.Normalize($"{product.Name} {product.Sku} {product.ShortLine}");
                if (expected != product.SearchText)
                {
                    await db.Products
                        .Where(p => p.Id == product.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.SearchText, expected), ct);
                }
            }

            lastId = batch[^1].Id;
        }
    }
}
