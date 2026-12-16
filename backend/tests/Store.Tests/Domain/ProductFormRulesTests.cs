using Store.BL.Dtos.Attributes;
using Store.BL.Dtos.Products;
using Store.BL.Services.Products;
using Store.DAL.Entities;

namespace Store.Tests.Domain;

/// <summary>בדיקת טופס המוצר מול המאפיינים של הקטגוריה ושדות החובה בפרסום (T-42, D17, D37, D39).</summary>
public sealed class ProductFormRulesTests
{
    private const int Color = 1, Handles = 2, Material = 3, Seats = 4;

    /// <summary>
    /// קטגוריה עם צבע (וריאציה, ערכים 11 ו-12, ו-13 מוסתר), ידיות (אפשרות מחיר, ערך 21), חומר (מידע, חובה, ערכים 31 ו-32)
    /// ומספר מושבים (מידע, מספר).
    /// </summary>
    private static readonly ProductFormDto Form = new([
        Field(Color, "צבע", "Option", "Variant", false, (11, true), (12, true), (13, false)),
        Field(Handles, "ידיות", "Option", "PriceOption", false, (21, true)),
        Field(Material, "חומר", "Option", "Info", true, (31, true), (32, true)),
        Field(Seats, "מושבים", "Number", "Info", false),
    ]);

    /// <summary>שדה בטופס.</summary>
    private static ProductFormAttributeDto Field(int id, string name, string type, string usage, bool required,
        params (int Id, bool Active)[] options) =>
        new(id, $"a{id}", name, type, null, true, required, false, usage, true, 1, "קטגוריה",
            options.Select(o => new ProductFormOptionDto(o.Id, $"ערך {o.Id}", null, null, o.Active)).ToList());

    /// <summary>וריאציה בצבע אחד.</summary>
    private static ProductVariantData Variant(int color, string? sku = "S-1", decimal? price = 1000) =>
        new(null, sku, price, null, 3, true, null, null, [new VariantOptionData(Color, color)], null);

    /// <summary>מוצר תקין לפרסום; כל בדיקה משנה בו שדה אחד.</summary>
    private static SaveProductRequest Valid() => new(
        "ספה", "S", null, null, null, null, null, [1], 1, "Purchase", "Published", [], null, null, null, null, null, null, 0m,
        null, null, null,
        [Variant(11, "S-1"), Variant(12, "S-2")],
        [new ProductPriceOptionData(Handles, 21, 150, true)],
        [],
        [new ProductAttributeValueData(Material, [31], null, null, null), new ProductAttributeValueData(Seats, null, 3, null, null)],
        [new ProductImageData("/a.webp", null, true, 21)],
        [],
        null);

    /// <summary>הבדיקה, כמוצר מפורסם.</summary>
    private static ProductFormRules.Problem? Check(SaveProductRequest r, bool published = true, Product? existing = null) =>
        ProductFormRules.Check(r, published, SaleType.Purchase, Form, existing);

    /// <summary>מוצר מלא ותקין עובר את כל הבדיקות.</summary>
    [Fact]
    public void Valid_Passes() => Assert.Null(Check(Valid()));

    /// <summary>שגיאות במבנה: השדה שמוחזר מצביע על הפריט שצריך לתקן.</summary>
    [Fact]
    public void Problems_PointToField()
    {
        Assert.Equal("Variants[1].Options", Check(Valid() with { Variants = [Variant(11), Variant(11, "S-2")] })!.Field);
        Assert.Equal("Variants[0].Options", Check(Valid() with
        {
            Variants = [new ProductVariantData(null, "S-1", 1000, null, 1, true, null, null, [], null)],
        })!.Field);
        Assert.Equal("Variants[0].Options", Check(Valid() with { Variants = [Variant(21)] })!.Field);
        Assert.Equal("PriceOptions[0]", Check(Valid() with { PriceOptions = [new ProductPriceOptionData(Color, 11, 10, true)] })!.Field);
        Assert.Equal("Attributes[0]", Check(Valid() with
        {
            Attributes = [new ProductAttributeValueData(Material, [31, 32], null, null, null)],
        })!.Field);
        Assert.Equal("Attributes[0]", Check(Valid() with
        {
            Attributes = [new ProductAttributeValueData(Seats, null, null, null, "שלושה")],
        })!.Field);
        Assert.Equal("Images[0].OptionId", Check(Valid() with { Images = [new ProductImageData("/a.webp", null, true, 31)] })!.Field);
    }

    /// <summary>ערך מוסתר: אסור להוסיף, מותר כשהמוצר כבר משתמש בו (D37).</summary>
    [Fact]
    public void HiddenOption_OnlyWhenAlreadyUsed()
    {
        var request = Valid() with { Variants = [Variant(13)] };
        Assert.NotNull(Check(request));

        var existing = new Product
        {
            Variants = [new ProductVariant { AttributeValues = [new VariantAttributeValue { AttributeId = Color, OptionId = 13 }] }],
        };
        Assert.Null(Check(request, existing: existing));
    }

    /// <summary>טיוטה נשמרת בלי מק"ט, מחיר, תמונה ושדות חובה; פרסום דורש אותם.</summary>
    [Fact]
    public void PublishFields_RequiredOnlyWhenPublished()
    {
        var draft = Valid() with
        {
            Sku = "",
            Variants = [Variant(11, sku: null, price: null)],
            Images = [],
            Attributes = [],
        };
        Assert.Null(Check(draft, published: false));

        Assert.Equal("Sku", Check(draft)!.Field);
        Assert.Equal("Variants[0].Sku", Check(draft with { Sku = "S" })!.Field);
        Assert.Equal("Variants[0].Price", Check(draft with { Sku = "S", Variants = [Variant(11, price: 0)] })!.Field);
        Assert.Equal("Images", Check(draft with { Sku = "S", Variants = [Variant(11)] })!.Field);
        Assert.Equal("Attributes", Check(draft with
        {
            Sku = "S",
            Variants = [Variant(11)],
            Images = [new ProductImageData("/a.webp", null, true, null)],
        })!.Field);
        Assert.Equal("Variants", Check(Valid() with { Variants = [] })!.Field);
    }

    /// <summary>
    /// מאפיין וריאציה מוסתר (D37) לא נדרש בפרסום; מאפיין וריאציה פעיל שחסר בווריאציה נדרש רק בפרסום, וטיוטה נשמרת בלעדיו
    /// (למשל אחרי שנוסף לקטגוריה מאפיין וריאציה חדש).
    /// </summary>
    [Fact]
    public void VariantAttributes_HiddenNotRequired_MissingOnlyBlocksPublish()
    {
        var fabric = Field(5, "בד", "Option", "Variant", false, (51, true)) with { IsActive = false };
        var size = Field(6, "מידה", "Option", "Variant", false, (61, true));

        Assert.Null(ProductFormRules.Check(Valid(), true, SaleType.Purchase, new ProductFormDto([.. Form.Attributes, fabric]), null));

        var withSize = new ProductFormDto([.. Form.Attributes, size]);
        Assert.Null(ProductFormRules.Check(Valid(), false, SaleType.Purchase, withSize, null));
        Assert.Equal("Variants[0].Options", ProductFormRules.Check(Valid(), true, SaleType.Purchase, withSize, null)!.Field);
    }

    /// <summary>"מחיר לפי הצעה": מחיר לא חובה בפרסום.</summary>
    [Fact]
    public void Quote_DoesNotRequirePrice() =>
        Assert.Null(ProductFormRules.Check(Valid() with { Variants = [Variant(11, price: null)] }, true, SaleType.Quote, Form, null));

    /// <summary>קטגוריה בלי מאפייני וריאציה: וריאציה אחת בלבד.</summary>
    [Fact]
    public void NoVariantAttributes_OneVariant()
    {
        var form = new ProductFormDto(Form.Attributes.Where(a => a.Usage != "Variant").ToList());
        var single = new ProductVariantData(null, "S-1", 1000, null, 1, true, null, null, [], null);
        var request = Valid() with { Variants = [single], Images = [new ProductImageData("/a.webp", null, true, null)] };

        Assert.Null(ProductFormRules.Check(request, true, SaleType.Purchase, form, null));
        Assert.Equal("Variants", ProductFormRules.Check(request with { Variants = [single, single with { Sku = "S-2" }] }, true,
            SaleType.Purchase, form, null)!.Field);
    }
}
