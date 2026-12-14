using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Seeding;

/// <summary>בדיקות מחולל הקטלוג, בלי מסד: מבנה, עקביות המחירים, ושאותו Seed יוצר אותם נתונים.</summary>
public sealed class CatalogGeneratorTests
{
    private static readonly DateTime Anchor = new SeedOptions().AnchorUtc;

    /// <summary>
    /// בונה את המבנה ונותן מזהים פיקטיביים לכל הישויות, כמו שהמסד היה נותן אחרי השמירה.
    /// </summary>
    private static CatalogTaxonomy TaxonomyWithIds()
    {
        var taxonomy = CatalogGenerator.GenerateTaxonomy(Anchor);
        var id = 1;
        taxonomy.Brands.ForEach(b => b.Id = id++);
        foreach (var attribute in taxonomy.AttributesByCode.Values)
        {
            attribute.Id = id++;
            attribute.Options.ForEach(o => o.Id = id++);
        }

        taxonomy.Categories.ForEach(c => c.Id = id++);
        return taxonomy;
    }

    /// <summary>יוצר מוצרים עם Seed נתון.</summary>
    private static List<Product> Products(int seed, int count) =>
        CatalogGenerator.GenerateProducts(new Random(seed), TaxonomyWithIds(), count, Anchor).ToList();

    /// <summary>עץ הקטגוריות לפי מפת האתר: 10 ראשיות ו-17 שמקבלות מוצרים, עם Slug ייחודי בכל רמה.</summary>
    [Fact]
    public void Taxonomy_MatchesSiteMap()
    {
        var taxonomy = CatalogGenerator.GenerateTaxonomy(Anchor);

        Assert.Equal(10, taxonomy.Categories.Count(c => c.Parent is null));
        Assert.Equal(17, taxonomy.Leaves.Count);
        Assert.Equal(taxonomy.Categories.Count, taxonomy.Categories.Select(c => c.Slug).Distinct().Count());
    }

    /// <summary>אותו Seed יוצר בדיוק אותם מוצרים, ו-Seed אחר יוצר מוצרים אחרים.</summary>
    [Fact]
    public void SameSeed_SameProducts()
    {
        static string Fingerprint(List<Product> products) => string.Join("|", products.Select(p =>
            $"{p.Sku}:{p.Name}:{p.MinPrice}:{p.Status}:{p.Variants.Count}:{string.Join(",", p.Variants.Select(v => v.Stock))}"));

        Assert.Equal(Fingerprint(Products(7, 200)), Fingerprint(Products(7, 200)));
        Assert.NotEqual(Fingerprint(Products(7, 200)), Fingerprint(Products(8, 200)));
    }

    /// <summary>
    /// כל מוצר עקבי: מק"טים ייחודיים, לפחות וריאציה אחת, המחיר האפקטיבי הוא הנמוך מבין מחיר ומבצע,
    /// ו"מחיר לפי הצעה" בלי מחירים.
    /// </summary>
    [Fact]
    public void Products_AreConsistent()
    {
        var products = Products(20261214, 500);
        var skus = products.Select(p => p.Sku).Concat(products.SelectMany(p => p.Variants).Select(v => v.Sku)).ToList();

        Assert.Equal(skus.Count, skus.Distinct().Count());
        Assert.All(products, p =>
        {
            Assert.NotEmpty(p.Variants);
            Assert.Single(p.Images, i => i.IsMain);
            if (p.SaleType == SaleType.Quote)
            {
                Assert.Null(p.MinPrice);
                Assert.Null(p.EffectiveMinPrice);
            }
            else
            {
                // D23: המחיר מחושב מהווריאציות שאפשר לקנות, ורק אם אין כאלה, מכולן.
                var purchasable = p.Variants.Where(v => v.IsAvailable && v.Stock is null or > 0).ToList();
                var priced = purchasable.Count > 0 ? purchasable : p.Variants;
                Assert.Equal(priced.Min(v => v.SalePrice ?? v.Price), p.EffectiveMinPrice);
                Assert.True(p.EffectiveMinPrice <= p.MinPrice);
                Assert.All(p.Variants, v => Assert.True(v.SalePrice is null || v.SalePrice < v.Price));
            }

            Assert.Equal(p.Variants.Any(v => v.IsAvailable && v.Stock is null or > 0), p.IsInStock);
        });
    }

    /// <summary>מוצר בחדר שינה יוצר וריאציה לכל שילוב של צבע ומידה, עם ערך לכל אחד משני המאפיינים.</summary>
    [Fact]
    public void BedroomProducts_HaveColorAndSizeVariants()
    {
        var taxonomy = TaxonomyWithIds();
        var bedroomLeaf = taxonomy.Leaves.First(l => l.Spec.SkuPrefix == "BS");
        var product = CatalogGenerator.GenerateProducts(new Random(1), taxonomy, 50, Anchor)
            .First(p => p.PrimaryCategoryId == bedroomLeaf.Category.Id && p.SaleType == SaleType.Purchase);

        Assert.All(product.Variants, v => Assert.Equal(2, v.AttributeValues.Count));
        Assert.True(product.Variants.Count >= 4);
    }
}
