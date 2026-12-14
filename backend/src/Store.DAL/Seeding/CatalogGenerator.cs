using Store.DAL.Entities;

namespace Store.DAL.Seeding;

/// <summary>קטגוריה שיש בה מוצרים, עם ההגדרה שלה והמאפיינים שהיא יורשת מהקטגוריה הראשית.</summary>
public sealed record SeedLeaf(Category Category, CategorySpec Spec, IReadOnlyList<AttributeBinding> Bindings);

/// <summary>מבנה הקטלוג שנוצר: מותגים, מאפיינים לפי קוד, כל הקטגוריות, והקטגוריות שמקבלות מוצרים.</summary>
public sealed class CatalogTaxonomy
{
    public List<Brand> Brands { get; } = [];
    public Dictionary<string, CatalogAttribute> AttributesByCode { get; } = [];
    public List<Category> Categories { get; } = [];
    public List<SeedLeaf> Leaves { get; } = [];
}

/// <summary>
/// מחולל הקטלוג. שני שלבים: קודם המבנה (קטגוריות, מאפיינים, מותגים) נשמר במסד ומקבל מזהים,
/// ואז המוצרים נוצרים עם המזהים האלה. אותו Random יוצר תמיד אותו קטלוג.
/// </summary>
public static class CatalogGenerator
{
    /// <summary>בונה את המותגים, ספריית המאפיינים ועץ הקטגוריות עם שיוך המאפיינים, לפי SeedData.</summary>
    public static CatalogTaxonomy GenerateTaxonomy(DateTime anchorUtc)
    {
        var taxonomy = new CatalogTaxonomy();
        var created = anchorUtc.AddYears(-4);

        taxonomy.Brands.AddRange(SeedData.Brands.Select(name => new Brand { Name = name }));

        foreach (var spec in SeedData.Attributes)
        {
            taxonomy.AttributesByCode[spec.Code] = new CatalogAttribute
            {
                Code = spec.Code,
                Name = spec.Name,
                DataType = spec.DataType,
                Unit = spec.Unit,
                CreatedAt = created,
                Options = spec.Options
                    .Select((o, i) => new AttributeOption { Label = o.Label, HexColor = o.Hex, SortOrder = i })
                    .ToList(),
            };
        }

        for (var i = 0; i < SeedData.Categories.Length; i++)
        {
            var spec = SeedData.Categories[i];
            var bindings = spec.Attributes ?? [];
            var root = NewCategory(spec, i, created);
            root.CategoryAttributes = bindings.Select((b, order) => new CategoryAttribute
            {
                Attribute = taxonomy.AttributesByCode[b.Code],
                Usage = b.Usage,
                IsFilter = b.IsFilter,
                IsRequired = b.IsRequired,
                ShowInSpecs = b.Usage != AttributeUsage.Variant,
                SortOrder = order,
            }).ToList();
            taxonomy.Categories.Add(root);

            if (spec.Children is null)
            {
                taxonomy.Leaves.Add(new SeedLeaf(root, spec, bindings));
                continue;
            }

            for (var c = 0; c < spec.Children.Length; c++)
            {
                var child = NewCategory(spec.Children[c], c, created);
                child.Parent = root;
                taxonomy.Categories.Add(child);
                taxonomy.Leaves.Add(new SeedLeaf(child, spec.Children[c], bindings));
            }
        }

        return taxonomy;
    }

    /// <summary>
    /// יוצר את המוצרים, מחולקים שווה בין הקטגוריות. דורש שהמבנה כבר נשמר ויש לו מזהים.
    /// לכל מוצר: וריאציות לפי צבע ומידה, מחירים, מלאי, מבצע ל-20% מהמוצרים, מאפיינים, תמונות ותוספות.
    /// </summary>
    public static IEnumerable<Product> GenerateProducts(Random random, CatalogTaxonomy taxonomy, int count, DateTime anchorUtc)
    {
        for (var n = 1; n <= count; n++)
        {
            var leaf = taxonomy.Leaves[(n - 1) % taxonomy.Leaves.Count];
            yield return GenerateProduct(random, taxonomy, leaf, n, anchorUtc);
        }
    }

    /// <summary>יוצר מוצר אחד בקטגוריה, עם כל הישויות שתלויות בו.</summary>
    private static Product GenerateProduct(Random random, CatalogTaxonomy taxonomy, SeedLeaf leaf, int number, DateTime anchorUtc)
    {
        var spec = leaf.Spec;
        var sku = $"{spec.SkuPrefix}-{number:D4}";
        var isQuote = random.Chance(0.03);
        // מוצר בייצור אישי נבנה לפי הזמנה, ולכן אין לו מלאי במחסן.
        var tracksStock = !isQuote && random.Chance(0.65);
        var createdAt = random.NextDate(anchorUtc.AddYears(-3), anchorUtc.AddDays(-1));
        var basePrice = random.NextPrice(spec.MinPrice, spec.MaxPrice);
        var onSale = !isQuote && random.Chance(0.2);

        var product = new Product
        {
            Sku = sku,
            NormalizedSku = sku.ToUpperInvariant(),
            Slug = $"{leaf.Category.Slug}-{number:D4}",
            Name = $"{spec.ProductWord} דגם {random.Pick(SeedData.Models)}",
            ShortLine = isQuote ? "בייצור אישי לפי מידה" : null,
            Description = $"{spec.ProductWord} איכותי, בעבודת יד, עם הובלה והרכבה עד הבית.",
            CareInstructions = "ניקוי במטלית לחה בלבד, בלי חומרי ניקוי חריפים. להרחיק ממקור חום ומשמש ישירה.",
            BrandId = random.Pick(taxonomy.Brands).Id,
            PrimaryCategoryId = leaf.Category.Id,
            SaleType = isQuote ? SaleType.Quote : SaleType.Purchase,
            Status = random.NextDouble() switch { < 0.90 => ProductStatus.Published, < 0.95 => ProductStatus.Hidden, _ => ProductStatus.Draft },
            Labels = (isQuote ? ProductLabels.CustomMade : ProductLabels.None)
                     | (createdAt > anchorUtc.AddDays(-60) ? ProductLabels.New : ProductLabels.None),
            WarrantyYears = random.Next(1, 11),
            LeadTimeMinDays = tracksStock ? 7 : 30,
            LeadTimeMaxDays = tracksStock ? 10 : 45,
            Width = random.Next(40, 301),
            Depth = random.Next(30, 221),
            Height = random.Next(40, 241),
            DeliveryFee = spec.SkuPrefix == "AC" ? (random.Chance(0.5) ? 0 : 100) : 100 + 50 * random.Next(0, 7),
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            UpdatedBy = "system:seed",
        };
        product.Categories.Add(new ProductCategory { CategoryId = leaf.Category.Id });

        AddVariants(random, taxonomy, leaf, product, basePrice, tracksStock, onSale, isQuote);
        AddInfoValues(random, taxonomy, leaf, product);
        AddPriceOptions(taxonomy, leaf, product);
        AddExtras(random, taxonomy, spec, product);
        product.RecalculateFromVariants();

        return product;
    }

    /// <summary>
    /// וריאציה לכל שילוב של ערכי מאפייני הווריאציה (2–4 צבעים × 2–4 מידות). מידה גדולה יותר יקרה יותר.
    /// במוצר בייצור אישי יש וריאציה אחת בלי מחיר.
    /// </summary>
    private static void AddVariants(Random random, CatalogTaxonomy taxonomy, SeedLeaf leaf, Product product,
        decimal basePrice, bool tracksStock, bool onSale, bool isQuote)
    {
        var variantAttributes = leaf.Bindings
            .Where(b => b.Usage == AttributeUsage.Variant)
            .Select(b => taxonomy.AttributesByCode[b.Code])
            .Select(a => (Attribute: a, Options: random.PickDistinct(a.Options, isQuote ? 1 : random.Next(2, 5))))
            .ToList();

        IEnumerable<List<(CatalogAttribute Attribute, AttributeOption Option, int Index)>> combinations = [[]];
        foreach (var (attribute, options) in variantAttributes)
        {
            combinations = combinations.SelectMany(combo => options.Select((option, index) =>
                new List<(CatalogAttribute, AttributeOption, int)>(combo) { (attribute, option, index) }));
        }

        var sortOrder = 0;
        foreach (var combo in combinations)
        {
            var sizeIndex = combo.Where(c => c.Attribute.Code == "mattress_size").Select(c => c.Index).FirstOrDefault();
            var price = isQuote ? 0 : basePrice + sizeIndex * 300;
            var stock = tracksStock ? (random.Chance(0.15) ? 0 : random.Next(1, 16)) : (int?)null;

            var variant = new ProductVariant
            {
                Sku = $"{product.Sku}-{sortOrder + 1:D2}",
                Price = price,
                SalePrice = onSale ? Math.Round(price * 0.85m / 10) * 10 - 10 : null,
                Stock = stock,
                IsAvailable = stock is null ? !random.Chance(0.03) : stock > 0,
                SortOrder = sortOrder++,
                CreatedAt = product.CreatedAt,
                UpdatedAt = product.CreatedAt,
                AttributeValues = combo
                    .Select(c => new VariantAttributeValue { AttributeId = c.Attribute.Id, OptionId = c.Option.Id })
                    .ToList(),
            };
            variant.NormalizedSku = variant.Sku.ToUpperInvariant();
            product.Variants.Add(variant);
        }
    }

    /// <summary>ערכי המאפיינים הקבועים של המוצר (חומר, מספר מושבים, נפתחת למיטה...) לפי הסוג של כל מאפיין.</summary>
    private static void AddInfoValues(Random random, CatalogTaxonomy taxonomy, SeedLeaf leaf, Product product)
    {
        foreach (var binding in leaf.Bindings.Where(b => b.Usage == AttributeUsage.Info))
        {
            var attribute = taxonomy.AttributesByCode[binding.Code];
            switch (attribute.DataType)
            {
                case AttributeDataType.Option:
                    product.AttributeValues.Add(new() { AttributeId = attribute.Id, OptionId = random.Pick(attribute.Options).Id });
                    break;
                case AttributeDataType.MultiOption:
                    product.AttributeValues.AddRange(random.PickDistinct(attribute.Options, random.Next(1, 3))
                        .Select(o => new ProductAttributeValue { AttributeId = attribute.Id, OptionId = o.Id }));
                    break;
                case AttributeDataType.Number:
                    product.AttributeValues.Add(new() { AttributeId = attribute.Id, NumberValue = NumberFor(random, attribute.Code) });
                    break;
                case AttributeDataType.Boolean:
                    product.AttributeValues.Add(new() { AttributeId = attribute.Id, BoolValue = random.Chance(0.4) });
                    break;
            }
        }
    }

    /// <summary>ערך מספרי סביר לכל מאפיין: מושבים 2–5, דלתות 2–8, רמת קושי 1–10.</summary>
    private static decimal NumberFor(Random random, string code) => code switch
    {
        "seats" => random.Next(2, 6),
        "doors_count" => random.Next(2, 9),
        "firmness" => random.Next(1, 11),
        _ => random.Next(1, 10),
    };

    /// <summary>אפשרויות שמוסיפות למחיר בלי מלאי (ידיות): הראשונה בלי תוספת, והשאר ב-150 ו-250 ₪.</summary>
    private static void AddPriceOptions(CatalogTaxonomy taxonomy, SeedLeaf leaf, Product product)
    {
        foreach (var binding in leaf.Bindings.Where(b => b.Usage == AttributeUsage.PriceOption))
        {
            var attribute = taxonomy.AttributesByCode[binding.Code];
            product.PriceOptions.AddRange(attribute.Options.Select((o, i) => new ProductPriceOption
            {
                AttributeId = attribute.Id,
                OptionId = o.Id,
                PriceDelta = i == 0 ? 0 : 50 + 100 * i,
                SortOrder = i,
            }));
        }
    }

    /// <summary>תמונות (אחת ראשית, ותמונה לכל צבע), ותוספות לחדרי שינה ומיטות.</summary>
    private static void AddExtras(Random random, CatalogTaxonomy taxonomy, CategorySpec spec, Product product)
    {
        product.Images.Add(new ProductImage
        {
            Url = $"/images/seed/{product.Slug}-main.webp",
            Alt = product.Name,
            IsMain = true,
        });

        var colorId = taxonomy.AttributesByCode["color"].Id;
        var colors = product.Variants
            .SelectMany(v => v.AttributeValues)
            .Where(v => v.AttributeId == colorId)
            .Select(v => v.OptionId)
            .Distinct()
            .ToList();
        product.Images.AddRange(colors.Select((optionId, i) => new ProductImage
        {
            Url = $"/images/seed/{product.Slug}-{i + 1}.webp",
            Alt = product.Name,
            SortOrder = i + 1,
            OptionId = optionId,
        }));

        if (spec.SkuPrefix is "BC" or "BS" or "BU" && random.Chance(0.5))
        {
            product.Addons.Add(new ProductAddon { Name = "פינוי רהיט ישן", PriceDelta = 250 });
        }

        if (spec.SkuPrefix == "BS" && random.Chance(0.5))
        {
            product.Addons.Add(new ProductAddon { Name = "2 מזרנים במחיר מיוחד", PriceDelta = 1800, SortOrder = 1 });
        }
    }

    /// <summary>קטגוריה חדשה לפי ההגדרה, מוצגת באתר ובתפריט.</summary>
    private static Category NewCategory(CategorySpec spec, int sortOrder, DateTime createdAt) => new()
    {
        Name = spec.Name,
        Slug = spec.Slug,
        SortOrder = sortOrder,
        CreatedAt = createdAt,
    };
}
