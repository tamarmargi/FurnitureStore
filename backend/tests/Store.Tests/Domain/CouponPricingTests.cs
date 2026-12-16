using Store.BL.Domain;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.Tests.Domain;

/// <summary>כללי הקופונים וההנחה בסל (T-47, F32, D41).</summary>
public sealed class CouponPricingTests
{
    private static readonly DateTime Now = new(2026, 12, 16, 10, 0, 0, DateTimeKind.Utc);
    private static readonly IReadOnlySet<int> Visible = new HashSet<int> { 100, 200 };

    /// <summary>קופון 10% לכל החנות, פעיל ובלי מגבלות; כל בדיקה משנה בו שדה.</summary>
    private static CouponRow Coupon(CouponType type = CouponType.Percent, decimal value = 10) =>
        new(1, "SAVE10", type, value, null, null, null, null, null, 0, true);

    /// <summary>וריאציה במחיר נתון (ובמבצע כשיש salePrice), בקטגוריה נתונה, עם הובלה 100.</summary>
    private static CartVariantRow Variant(int id, decimal price, decimal? salePrice = null, int category = 100) => new()
    {
        VariantId = id, Sku = $"V-{id}", Price = price, SalePrice = salePrice, IsAvailable = true, ProductId = id,
        ProductName = $"מוצר {id}", Slug = $"p-{id}", Status = ProductStatus.Published, SaleType = SaleType.Purchase,
        DeliveryFee = 100, CategoryIds = [category], VariantValues = [], Addons = [], PriceOptions = [],
    };

    /// <summary>הסל עם הקופון: ספה 3,000 (קטגוריה 100), כורסה במבצע 1,000→800 (100), ושולחן 2,000 (קטגוריה 200).</summary>
    private static Store.BL.Dtos.Cart.CartDto Price(CouponRow coupon, IReadOnlySet<int>? scope = null) =>
        CartPricing.Price(
            [new CartItemRow(1, 1, 1, [], []), new CartItemRow(2, 2, 1, [], []), new CartItemRow(3, 3, 1, [], [])],
            new[] { Variant(1, 3000), Variant(2, 1000, 800), Variant(3, 2000, category: 200) }.ToDictionary(v => v.VariantId),
            Visible,
            new CartCoupon(coupon, scope, Now));

    /// <summary>10%: רק על מה שלא במבצע (3,000 + 2,000), לא על ההובלה. הסכום הסופי = 5,800 - 500 + 300.</summary>
    [Fact]
    public void Percent_SkipsSaleItemsAndDelivery()
    {
        var cart = Price(Coupon());

        Assert.Equal(500, cart.Discount);
        Assert.Equal(5800 - 500 + 300, cart.Total);
        Assert.Equal(new Store.BL.Dtos.Cart.CartCouponDto("SAVE10", 500, null, null), cart.Coupon);
        Assert.True(cart.CanCheckout);
    }

    /// <summary>סכום קבוע: לא יותר מהסכום שהקופון חל עליו, ותמיד נשאר לפחות 1 ש"ח לתשלום.</summary>
    [Fact]
    public void Fixed_CappedAtEligibleAmount()
    {
        Assert.Equal(300, Price(Coupon(CouponType.FixedAmount, 300)).Discount);
        Assert.Equal(1999, Price(Coupon(CouponType.FixedAmount, 9000), new HashSet<int> { 200 }).Discount);
    }

    /// <summary>קופון של קטגוריה: רק מוצרים ממנה (השולחן, 10% מ-2,000).</summary>
    [Fact]
    public void Category_OnlyItsProducts() => Assert.Equal(200, Price(Coupon(), new HashSet<int> { 200 }).Discount);

    /// <summary>
    /// קופון שלא חל: אין הנחה, יש הסבר, ואי אפשר להמשיך לתשלום עד שמסירים אותו. מושבת, עוד לא התחיל, פג, נוצל, מינימום,
    /// ובלי מוצר מתאים.
    /// </summary>
    [Fact]
    public void NotApplicable_BlocksCheckoutWithReason()
    {
        var cases = new (CouponRow Coupon, IReadOnlySet<int>? Scope, string Issue)[]
        {
            (Coupon() with { IsActive = false }, null, CouponRules.Inactive),
            (Coupon() with { ValidFrom = Now.AddMinutes(1) }, null, CouponRules.NotStarted),
            (Coupon() with { ValidTo = Now }, null, CouponRules.Expired),
            (Coupon() with { UsageLimit = 3, UsedCount = 3 }, null, CouponRules.Exhausted),
            (Coupon() with { MinOrderAmount = 6000 }, null, CouponRules.MinOrderNotMet),
            (Coupon(), new HashSet<int>(), CouponRules.NotApplicable),
        };

        foreach (var (coupon, scope, issue) in cases)
        {
            var cart = Price(coupon, scope);
            Assert.Equal(0, cart.Discount);
            Assert.Equal(issue, cart.Coupon!.Issue);
            Assert.False(string.IsNullOrEmpty(cart.Coupon.IssueMessage));
            Assert.False(cart.CanCheckout);
            Assert.Equal(5800 + 300, cart.Total);
        }
    }

    /// <summary>תאריכים: ימים בשעון ישראל, היום האחרון כולל, הלוך וחזור.</summary>
    [Fact]
    public void IsraelDays_RoundTrip()
    {
        var (from, to) = CouponRules.ToUtcRange(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31));

        Assert.Equal(new DateTime(2026, 6, 30, 21, 0, 0), from);
        Assert.Equal(new DateTime(2026, 7, 31, 21, 0, 0), to);
        Assert.Equal((new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)), CouponRules.ToIsraelDays(from, to));
        Assert.Equal(((DateOnly?)null, (DateOnly?)null), CouponRules.ToIsraelDays(null, null));
    }

    /// <summary>אחוז מעוגל לאגורה.</summary>
    [Fact]
    public void Percent_RoundsToAgora() =>
        Assert.Equal(116.67m, CouponRules.Discount(Coupon(value: 7), 1666.66m));
}
