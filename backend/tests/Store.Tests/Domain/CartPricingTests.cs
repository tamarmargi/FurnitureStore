using Store.BL.Domain;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.Tests.Domain;

/// <summary>בדיקות חישוב הסל בשרת (R4, F30): מחירים, הובלה, ושורות שאי אפשר לקנות.</summary>
public sealed class CartPricingTests
{
    private const int Handles = 50;
    private const int Silver = 501;
    private const int Gold = 502;
    private const int Removal = 7;
    private const int Mattresses = 8;

    private static readonly IReadOnlySet<int> Visible = new HashSet<int> { 100 };

    /// <summary>
    /// ארון במבצע (3,000 → 2,500) עם הובלה 250, ידיות כסף (0) או זהב (+120), ותוספת פינוי (+250) ותוספת שהוסרה.
    /// </summary>
    private static CartVariantRow Closet(int? stock = null, bool isAvailable = true,
        ProductStatus status = ProductStatus.Published, int variantId = 1) => new()
    {
        VariantId = variantId,
        Sku = $"CL-{variantId}",
        Price = 3000,
        SalePrice = 2500,
        Stock = stock,
        IsAvailable = isAvailable,
        ProductId = 10,
        ProductName = "ארון דגם ונציה",
        Slug = "closet-0010",
        Status = status,
        SaleType = SaleType.Purchase,
        DeliveryFee = 250,
        CategoryIds = [100],
        VariantValues = [new CartChoiceRow("צבע", "אפור")],
        Addons = [new(Removal, "פינוי רהיט ישן", 250, IsActive: true), new(Mattresses, "מזרנים", 1800, IsActive: false)],
        PriceOptions =
        [
            new(Handles, "ידיות", Silver, "כסף", 0, IsAvailable: true),
            new(Handles, "ידיות", Gold, "זהב", 120, IsAvailable: true),
        ],
    };

    /// <summary>שורה בסל.</summary>
    private static CartItemRow Item(int id, int quantity, int variantId = 1, int[]? addons = null, int[]? options = null) =>
        new(id, variantId, quantity, addons ?? [], options ?? [Silver]);

    /// <summary>מחשב סל משורות ווריאציות.</summary>
    private static Store.BL.Dtos.Cart.CartDto Price(IReadOnlyList<CartItemRow> items, params CartVariantRow[] variants) =>
        CartPricing.Price(items, variants.ToDictionary(v => v.VariantId), Visible);

    /// <summary>
    /// 2 ארונות עם ידיות זהב ופינוי: יחידה 2,500 + 120 + 250 = 2,870, שורה 5,740, חיסכון 1,000, הובלה 2 × 250 = 500.
    /// </summary>
    [Fact]
    public void Line_IncludesSaleOptionsAddonsAndDeliveryTimesQuantity()
    {
        var cart = Price([Item(1, 2, addons: [Removal], options: [Gold])], Closet());

        var line = Assert.Single(cart.Lines);
        Assert.Equal(2870, line.UnitPrice);
        Assert.Equal(3370, line.RegularUnitPrice);
        Assert.Equal(5740, line.LineTotal);
        Assert.Equal(1000, line.LineSavings);
        Assert.Equal(500, line.DeliveryFee);
        Assert.Equal((5740m, 500m, 6240m, 1000m), (cart.Subtotal, cart.DeliveryTotal, cart.Total, cart.Savings));
        Assert.Equal(2, cart.ItemCount);
        Assert.True(cart.CanCheckout);
        Assert.Contains(line.Choices, c => c is { Name: "ידיות", Value: "זהב", PriceDelta: 120 });
    }

    /// <summary>
    /// שורה עם בעיה מסומנת ולא נספרת בסכומים, ואי אפשר להמשיך לתשלום: מוצר שהוסתר, וריאציה שאזלה,
    /// ותוספת שהוסרה מהמוצר.
    /// </summary>
    [Theory]
    [InlineData("hidden", CartPricing.ProductUnavailable)]
    [InlineData("soldOut", CartPricing.OutOfStock)]
    [InlineData("addonRemoved", CartPricing.OptionUnavailable)]
    public void UnavailableLine_IsFlaggedAndExcluded(string scenario, string issue)
    {
        var variant = scenario switch
        {
            "hidden" => Closet(status: ProductStatus.Hidden),
            "soldOut" => Closet(stock: 0),
            _ => Closet(),
        };
        var item = scenario == "addonRemoved" ? Item(1, 1, addons: [Mattresses]) : Item(1, 1);

        var cart = Price([item, Item(2, 1, variantId: 2)], variant, Closet(variantId: 2));

        Assert.Equal(issue, cart.Lines[0].Issue);
        Assert.NotNull(cart.Lines[0].IssueMessage);
        Assert.Null(cart.Lines[1].Issue);
        Assert.Equal(2500, cart.Subtotal);
        Assert.False(cart.CanCheckout);
    }

    /// <summary>המלאי נבדק על סך הכמות של אותה וריאציה בכל השורות: 2 + 2 כשבמלאי 3 = שתי השורות מסומנות.</summary>
    [Fact]
    public void StockCheckedAcrossLinesOfSameVariant()
    {
        var cart = Price([Item(1, 2), Item(2, 2, addons: [Removal])], Closet(stock: 3));

        Assert.All(cart.Lines, l => Assert.Equal(CartPricing.QuantityUnavailable, l.Issue));
        Assert.Equal(0, cart.Total);
    }

    /// <summary>סל ריק: סכומים 0 ואין מעבר לתשלום.</summary>
    [Fact]
    public void EmptyCart_CannotCheckout()
    {
        var cart = Price([]);

        Assert.Empty(cart.Lines);
        Assert.False(cart.CanCheckout);
    }

    /// <summary>
    /// הבחירות: בדיוק ערך אחד לכל מאפיין עם תוספת מחיר, תוספת פעילה בלבד, ובלי כפילויות.
    /// </summary>
    [Theory]
    [InlineData(new int[0], new[] { Silver }, null)]
    [InlineData(new[] { Removal }, new[] { Gold }, null)]
    [InlineData(new int[0], new int[0], "PriceOptionIds")]
    [InlineData(new int[0], new[] { Silver, Gold }, "PriceOptionIds")]
    [InlineData(new int[0], new[] { 999 }, "PriceOptionIds")]
    [InlineData(new[] { Mattresses }, new[] { Silver }, "AddonIds")]
    [InlineData(new[] { Removal, Removal }, new[] { Silver }, "AddonIds")]
    public void SelectionRules(int[] addons, int[] options, string? errorField)
    {
        var error = CartPricing.FindSelectionError(Closet(), addons, options);

        Assert.Equal(errorField, error?.Field);
    }
}
