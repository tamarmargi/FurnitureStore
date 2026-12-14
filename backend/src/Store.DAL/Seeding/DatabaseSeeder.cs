using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Store.DAL.Entities;

namespace Store.DAL.Seeding;

/// <summary>
/// יוצר מחדש את כל נתוני הבדיקה (T-03): מוחק את הקטלוג, ההזמנות והפניות, ויוצר אותם מחדש עם Seed קבוע.
/// משתמשים, תפקידים ומפתחות הצפנה לא נמחקים. ההוספה נעשית במנות, כדי שהזיכרון לא יגדל עם 100,000 הזמנות.
/// </summary>
public sealed class DatabaseSeeder(AppDbContext db, ILogger<DatabaseSeeder> logger)
{
    private const int ProductBatchSize = 250;
    private const int OrderBatchSize = 1_000;
    private const int LeadBatchSize = 2_000;

    /// <summary>
    /// מוחק ויוצר את כל הנתונים לפי הסדר: מבנה הקטלוג, מוצרים, הזמנות, "הכי נמכרים" ופניות.
    /// אותן הגדרות יוצרות תמיד אותם נתונים (חוץ מהמזהים, שהמסד ממשיך למספר).
    /// </summary>
    public async Task SeedAsync(SeedOptions options, CancellationToken ct)
    {
        var random = new Random(options.RandomSeed);
        db.ChangeTracker.AutoDetectChangesEnabled = false;

        await ClearAsync(ct);

        var taxonomy = CatalogGenerator.GenerateTaxonomy(options.AnchorUtc);
        db.Brands.AddRange(taxonomy.Brands);
        db.Attributes.AddRange(taxonomy.AttributesByCode.Values);
        db.Categories.AddRange(taxonomy.Categories);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var products = await InsertInBatchesAsync(
            CatalogGenerator.GenerateProducts(random, taxonomy, options.ProductCount, options.AnchorUtc), ProductBatchSize, ct);
        logger.LogInformation("Seeded {Count} products in {Categories} categories", products, taxonomy.Leaves.Count);

        var variants = await LoadOrderableVariantsAsync(ct);
        var orders = await InsertInBatchesAsync(OrderGenerator.Generate(random, variants, options), OrderBatchSize, ct);
        logger.LogInformation("Seeded {Count} orders", orders);

        await UpdateSalesCountsAsync(ct);

        var productIds = variants.Select(v => v.ProductId).Distinct().Order().ToList();
        var leads = await InsertInBatchesAsync(LeadGenerator.Generate(random, productIds, options), LeadBatchSize, ct);
        logger.LogInformation("Seeded {Count} leads", leads);
    }

    /// <summary>מוחק את כל נתוני הקטלוג, ההזמנות והפניות, מהטבלאות התלויות אל הטבלאות שהן תלויות בהן.</summary>
    private async Task ClearAsync(CancellationToken ct)
    {
        await db.OrderStatusHistory.ExecuteDeleteAsync(ct);
        await db.PaymentTransactions.ExecuteDeleteAsync(ct);
        await db.OrderItems.ExecuteDeleteAsync(ct);
        await db.Orders.ExecuteDeleteAsync(ct);
        await db.LeadStatusHistory.ExecuteDeleteAsync(ct);
        await db.Leads.ExecuteDeleteAsync(ct);
        await db.CartItems.ExecuteDeleteAsync(ct);
        await db.Carts.ExecuteDeleteAsync(ct);
        await db.Coupons.ExecuteDeleteAsync(ct);
        await db.RelatedProducts.ExecuteDeleteAsync(ct);
        await db.ProductImages.ExecuteDeleteAsync(ct);
        await db.ProductAddons.ExecuteDeleteAsync(ct);
        await db.ProductPriceOptions.ExecuteDeleteAsync(ct);
        await db.VariantAttributeValues.ExecuteDeleteAsync(ct);
        await db.ProductAttributeValues.ExecuteDeleteAsync(ct);
        await db.ProductVariants.ExecuteDeleteAsync(ct);
        await db.ProductCategories.ExecuteDeleteAsync(ct);
        await db.Products.ExecuteDeleteAsync(ct);
        await db.CategoryAttributes.ExecuteDeleteAsync(ct);
        await db.Categories.Where(c => c.ParentId != null).ExecuteDeleteAsync(ct);
        await db.Categories.ExecuteDeleteAsync(ct);
        await db.AttributeOptions.ExecuteDeleteAsync(ct);
        await db.Attributes.ExecuteDeleteAsync(ct);
        await db.Brands.ExecuteDeleteAsync(ct);
        logger.LogInformation("Cleared catalog, orders and leads");
    }

    /// <summary>שומר את הישויות במנות, ומנקה את ה-ChangeTracker אחרי כל מנה. מחזיר כמה נשמרו.</summary>
    private async Task<int> InsertInBatchesAsync<T>(IEnumerable<T> entities, int batchSize, CancellationToken ct) where T : class
    {
        var count = 0;
        foreach (var batch in entities.Chunk(batchSize))
        {
            db.Set<T>().AddRange(batch);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
            count += batch.Length;
        }

        return count;
    }

    /// <summary>הווריאציות שלקוח יכול להזמין (מוצר מוצג, לרכישה, וריאציה זמינה), עם המחיר בפועל ושמות האפשרויות.</summary>
    private async Task<List<SeedVariant>> LoadOrderableVariantsAsync(CancellationToken ct)
    {
        var rows = await db.ProductVariants
            .AsNoTracking()
            .Where(v => v.IsAvailable
                        && v.Product.Status == ProductStatus.Published
                        && v.Product.SaleType == SaleType.Purchase)
            .OrderBy(v => v.Id)
            .Select(v => new
            {
                v.ProductId,
                v.Id,
                v.Product.Name,
                v.Sku,
                Price = v.SalePrice ?? v.Price,
                v.Product.DeliveryFee,
                Options = v.AttributeValues.Select(a => new { a.Attribute.Name, a.Option.Label }).ToList(),
            })
            .ToListAsync(ct);

        return rows
            .Select(r => new SeedVariant(r.ProductId, r.Id, r.Name, r.Sku, r.Price, r.DeliveryFee,
                OrderGenerator.OptionsJson(r.Options.Select(o => (o.Name, o.Label)))))
            .ToList();
    }

    /// <summary>
    /// SalesCount של כל מוצר = כמות היחידות בהזמנות ששולמו ולא בוטלו, כדי שמיון "הכי נמכרים" יתאים להזמנות.
    /// 5% מהמוצרים המוצגים עם הכי הרבה מכירות מקבלים את התווית "הכי נמכר".
    /// </summary>
    private async Task UpdateSalesCountsAsync(CancellationToken ct)
    {
        await db.Products.ExecuteUpdateAsync(s => s.SetProperty(
            p => p.SalesCount,
            p => db.OrderItems
                .Where(i => i.ProductId == p.Id
                            && i.Order.Status != OrderStatus.PendingPayment
                            && i.Order.Status != OrderStatus.Cancelled)
                .Sum(i => (int?)i.Quantity) ?? 0), ct);

        var published = await db.Products.CountAsync(p => p.Status == ProductStatus.Published, ct);
        var topIds = await db.Products
            .Where(p => p.Status == ProductStatus.Published)
            .OrderByDescending(p => p.SalesCount)
            .ThenBy(p => p.Id)
            .Take(Math.Max(1, published / 20))
            .Select(p => p.Id)
            .ToListAsync(ct);

        await db.Products
            .Where(p => topIds.Contains(p.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Labels, p => p.Labels | ProductLabels.BestSeller), ct);
    }
}
