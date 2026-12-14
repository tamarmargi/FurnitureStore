using Store.BL.Mapping;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.Tests.Domain;

/// <summary>בדיקות בניית עמוד המוצר מנתוני המסד (R3): מטריצת וריאציות, זמינות, מחירים, אפשרויות ומפרט.</summary>
public sealed class ProductDetailsMappingTests
{
    private const int Color = 1;
    private const int Size = 2;
    private const int Width = 3;
    private const int Drawers = 4;
    private const int Materials = 5;
    private const int Handles = 6;

    private const int Gray = 10;
    private const int Blue = 11;
    private const int Size90 = 20;
    private const int Size120 = 21;

    /// <summary>מאפיין המידה לפני הצבע, כמו בקטגוריה, כדי לבדוק שהסדר נקבע לפי השיוך ולא לפי המזהה.</summary>
    private static readonly AttributeBindingRow[] Bindings =
    [
        new(Size, AttributeUsage.Variant, ShowInSpecs: false, Order: 0),
        new(Color, AttributeUsage.Variant, ShowInSpecs: false, Order: 1),
        new(Drawers, AttributeUsage.Info, ShowInSpecs: true, Order: 2),
        new(Width, AttributeUsage.Info, ShowInSpecs: true, Order: 3),
        new(Materials, AttributeUsage.Info, ShowInSpecs: false, Order: 4),
        new(Handles, AttributeUsage.PriceOption, ShowInSpecs: false, Order: 5),
    ];

    /// <summary>ערך צבע בווריאציה.</summary>
    private static VariantValueRow ColorValue(int optionId, int sortOrder) =>
        new(Color, "color", "צבע", optionId, optionId == Gray ? "אפור" : "כחול", "#888888", null, sortOrder);

    /// <summary>ערך מידה בווריאציה.</summary>
    private static VariantValueRow SizeValue(int optionId) =>
        new(Size, "size", "מידה", optionId, optionId == Size90 ? "90/190" : "120/190", null, null, optionId);

    /// <summary>
    /// מיטה בשתי מידות ושני צבעים: הכחול קיים רק בווריאציה שאזלה, וה-90 בכחול במבצע עם זמן אספקה משלה.
    /// </summary>
    private static ProductDetailsRow Bed(SaleType saleType = SaleType.Purchase) => new()
    {
        Id = 7,
        Sku = "BS-0007",
        Slug = "bed-0007",
        Name = "מיטה דגם ונציה",
        SaleType = saleType,
        Labels = ProductLabels.New,
        MinPrice = 2000,
        MaxPrice = 2500,
        MinSalePrice = null,
        EffectiveMinPrice = 2000,
        IsInStock = true,
        LeadTimeMinDays = 7,
        LeadTimeMaxDays = 10,
        DeliveryFee = 250,
        Images = [],
        Variants =
        [
            new(1, "BS-0007-1", 2000, null, 3, true, null, null, [ColorValue(Gray, 1), SizeValue(Size90)]),
            new(2, "BS-0007-2", 2500, 2100, null, true, 30, 45, [ColorValue(Gray, 1), SizeValue(Size120)]),
            new(3, "BS-0007-3", 2500, null, 0, true, null, null, [ColorValue(Blue, 0), SizeValue(Size120)]),
        ],
        PriceOptions =
        [
            new(Handles, "handles", "ידיות", 31, "זהב", "#d4af37", null, 120, IsAvailable: false, SortOrder: 1),
            new(Handles, "handles", "ידיות", 30, "כסף", "#c0c0c0", null, 0, IsAvailable: true, SortOrder: 0),
        ],
        Addons = [new(5, "פינוי רהיט ישן", 250)],
        InfoValues =
        [
            new(Width, "width", "רוחב", AttributeDataType.Number, "ס\"מ", null, null, 180.50m, null, null),
            new(Drawers, "storage", "אחסון", AttributeDataType.MultiOption, null, "מגירות", 2, null, null, null),
            new(Drawers, "storage", "אחסון", AttributeDataType.MultiOption, null, "ארגז מצעים", 1, null, null, null),
            new(Materials, "materials", "חומרים", AttributeDataType.Text, null, null, null, null, null, "עץ מלא"),
            new(99, "unbound", "לא משויך", AttributeDataType.Boolean, null, null, null, null, true, null),
        ],
    };

    /// <summary>המאפיינים בסדר הקטגוריה, והערכים בסדר שלהם. ערך שקיים רק בווריאציה שאזלה מסומן לא זמין (F07).</summary>
    [Fact]
    public void VariantAttributes_OrderedAndMarkedUnavailable()
    {
        var dto = Bed().ToDetailsDto([], Bindings);

        Assert.Equal([Size, Color], dto.VariantAttributes.Select(a => a.Id));
        var colors = dto.VariantAttributes[1].Options;
        Assert.Equal([Blue, Gray], colors.Select(o => o.Id));
        Assert.False(colors.Single(o => o.Id == Blue).IsAvailable);
        Assert.True(colors.Single(o => o.Id == Gray).IsAvailable);
        Assert.All(dto.VariantAttributes[0].Options, o => Assert.True(o.IsAvailable));
    }

    /// <summary>
    /// כל וריאציה עם הערכים שלה בסדר המאפיינים, מחיר בפועל וחיסכון במבצע (F08), וזמן אספקה של הווריאציה או של המוצר.
    /// </summary>
    [Fact]
    public void Variants_HavePricesSavingsAndLeadTimes()
    {
        var variants = Bed().ToDetailsDto([], Bindings).Variants;

        Assert.Equal([Size90, Gray], variants[0].OptionIds);
        Assert.Equal((2000m, 2000m, (decimal?)null), (variants[0].RegularPrice!.Value, variants[0].Price!.Value, variants[0].Savings));
        Assert.Equal((7, 10), (variants[0].LeadTimeMinDays!.Value, variants[0].LeadTimeMaxDays!.Value));

        Assert.Equal((2500m, 2100m, 400m), (variants[1].RegularPrice!.Value, variants[1].Price!.Value, variants[1].Savings!.Value));
        Assert.True(variants[1].IsMadeToOrder);
        Assert.Equal((30, 45), (variants[1].LeadTimeMinDays!.Value, variants[1].LeadTimeMaxDays!.Value));

        Assert.False(variants[2].IsAvailable);
        Assert.False(variants[2].IsMadeToOrder);
    }

    /// <summary>אפשרויות המחיר לפי הסדר שנקבע, כולל אפשרות לא זמינה (מוצגת באפור).</summary>
    [Fact]
    public void PriceOptions_GroupedAndOrdered()
    {
        var group = Assert.Single(Bed().ToDetailsDto([], Bindings).PriceOptions);

        Assert.Equal("handles", group.Code);
        Assert.Equal([30, 31], group.Options.Select(o => o.Id));
        Assert.Equal([0m, 120m], group.Options.Select(o => o.PriceDelta!.Value));
        Assert.False(group.Options[1].IsAvailable);
    }

    /// <summary>
    /// המפרט: רק מאפיינים שמסומנים "מוצג במפרט", בסדר הקטגוריה; ערכים מרובים בשורה אחת לפי הסדר, ומספר עם יחידה.
    /// </summary>
    [Fact]
    public void Specs_OnlyShownAttributesFormatted()
    {
        var specs = Bed().ToDetailsDto([], Bindings).Specs;

        Assert.Equal(["storage", "width"], specs.Select(s => s.Code));
        Assert.Equal("ארגז מצעים, מגירות", specs[0].Value);
        Assert.Equal("180.5 ס\"מ", specs[1].Value);
    }

    /// <summary>מוצר "מחיר לפי הצעה": אין אף מחיר בעמוד, גם לא בווריאציות, באפשרויות ובתוספות.</summary>
    [Fact]
    public void QuoteProduct_HidesAllPrices()
    {
        var dto = Bed(SaleType.Quote).ToDetailsDto([], Bindings);

        Assert.True(dto.IsPriceOnRequest);
        Assert.Null(dto.MinPrice ?? dto.MaxPrice ?? dto.Price);
        Assert.All(dto.Variants, v => Assert.Null(v.RegularPrice ?? v.Price ?? v.Savings));
        Assert.All(dto.PriceOptions.SelectMany(g => g.Options), o => Assert.Null(o.PriceDelta));
        Assert.All(dto.Addons, a => Assert.Null(a.PriceDelta));
        Assert.DoesNotContain("OutOfStock", dto.Labels);
    }
}
