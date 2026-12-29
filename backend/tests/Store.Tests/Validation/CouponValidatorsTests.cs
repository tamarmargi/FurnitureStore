using Store.BL.Dtos.Coupons;
using Store.BL.Validation;
using Store.DAL.Entities;

namespace Store.Tests.Validation;

/// <summary>בדיקות ה-Validator של טופס הקופון (T-60, D41): קוד, סוג וערך, מינימום, תאריכים ומכסה.</summary>
public sealed class CouponValidatorsTests
{
    private readonly SaveCouponRequestValidator _validator = new();

    /// <summary>קופון תקין של 10% בלי מינימום, בלי תאריכים ובלי מכסה.</summary>
    private static SaveCouponRequest Coupon() =>
        new("SUMMER-10", "Percent", 10m, null, null, null, null, null, true, null);

    /// <summary>קופון תקין עובר, וגם קוד באותיות קטנות (הוא מנורמל לגדולות).</summary>
    [Fact]
    public void ValidCoupon_Passes()
    {
        Assert.True(_validator.Validate(Coupon()).IsValid);
        Assert.True(_validator.Validate(Coupon() with { Code = "summer-10" }).IsValid);
    }

    /// <summary>הקוד: 4 עד 30 אותיות באנגלית וספרות, מקפים רק ביניהן, בלי עברית ובלי רווחים.</summary>
    [Theory]
    [InlineData("ABCD", true)]
    [InlineData("A1-B2-C3", true)]
    [InlineData("ABC", false)]
    [InlineData("-ABCD", false)]
    [InlineData("AB--CD", false)]
    [InlineData("קיץ2026", false)]
    [InlineData("AB CD", false)]
    [InlineData("", false)]
    public void Code_Rules(string code, bool valid)
    {
        Assert.Equal(valid, _validator.Validate(Coupon() with { Code = code }).IsValid);
    }

    /// <summary>קוד של 30 תווים עובר ו-31 נכשל.</summary>
    [Fact]
    public void Code_MaxLength()
    {
        Assert.True(_validator.Validate(Coupon() with { Code = new string('A', 30) }).IsValid);
        Assert.False(_validator.Validate(Coupon() with { Code = new string('A', 31) }).IsValid);
    }

    /// <summary>אחוזים בין 1 ל-90, סכום קבוע בין 1 ל-100,000, ועד שתי ספרות אחרי הנקודה.</summary>
    [Theory]
    [InlineData("Percent", 1, true)]
    [InlineData("Percent", 90, true)]
    [InlineData("Percent", 91, false)]
    [InlineData("Percent", 0.5, false)]
    [InlineData("FixedAmount", 100000, true)]
    [InlineData("FixedAmount", 100001, false)]
    [InlineData("FixedAmount", 49.99, true)]
    [InlineData("FixedAmount", 49.999, false)]
    public void Value_ByType(string type, double value, bool valid)
    {
        Assert.Equal(valid, _validator.Validate(Coupon() with { Type = type, Value = (decimal)value }).IsValid);
    }

    /// <summary>סוג לא מוכר, סוג שנשלח כמספר, או ערך חסר נכשלים.</summary>
    [Fact]
    public void Type_AndMissingValue()
    {
        Assert.Contains(_validator.Validate(Coupon() with { Type = "BuyOneGetOne" }).Errors, e => e.PropertyName == "Type");
        Assert.Contains(_validator.Validate(Coupon() with { Type = "0" }).Errors, e => e.PropertyName == "Type");
        Assert.Contains(_validator.Validate(Coupon() with { Value = null }).Errors, e => e.PropertyName == "Value");
        Assert.Equal(CouponType.FixedAmount, SaveCouponRequestValidator.ParseType("fixedamount"));
    }

    /// <summary>תאריך סיום לפני תאריך ההתחלה נכשל; אותו יום עובר; תאריך מחוץ ל-2020 עד 2100 נכשל.</summary>
    [Fact]
    public void Dates()
    {
        var start = new DateOnly(2027, 3, 1);

        Assert.True(_validator.Validate(Coupon() with { ValidFrom = start, ValidTo = start }).IsValid);
        Assert.Contains(_validator.Validate(Coupon() with { ValidFrom = start, ValidTo = start.AddDays(-1) }).Errors,
            e => e.PropertyName == "ValidTo");
        Assert.Contains(_validator.Validate(Coupon() with { ValidFrom = new DateOnly(2019, 12, 31) }).Errors,
            e => e.PropertyName == "ValidFrom");
        Assert.Contains(_validator.Validate(Coupon() with { ValidTo = new DateOnly(2101, 1, 1) }).Errors,
            e => e.PropertyName == "ValidTo");
    }

    /// <summary>
    /// מינימום הזמנה בין 1 ל-1,000,000 ועד שתי ספרות אחרי הנקודה; מכסה בין 1 ל-1,000,000; קטגוריה חיובית. הגבולות עוברים,
    /// ואפס, שלילי ומעל הגבול נכשלים.
    /// </summary>
    [Fact]
    public void MinimumUsageAndCategory()
    {
        void Fails(SaveCouponRequest request, string field) =>
            Assert.Contains(_validator.Validate(request).Errors, e => e.PropertyName == field);

        Assert.True(_validator.Validate(Coupon() with { MinOrderAmount = 1m, UsageLimit = 1, CategoryId = 3 }).IsValid);
        Assert.True(_validator.Validate(Coupon() with { MinOrderAmount = 1_000_000m, UsageLimit = 1_000_000 }).IsValid);
        Fails(Coupon() with { MinOrderAmount = 0m }, "MinOrderAmount");
        Fails(Coupon() with { MinOrderAmount = -1m }, "MinOrderAmount");
        Fails(Coupon() with { MinOrderAmount = 1_000_001m }, "MinOrderAmount");
        Fails(Coupon() with { MinOrderAmount = 10.555m }, "MinOrderAmount");
        Fails(Coupon() with { UsageLimit = 0 }, "UsageLimit");
        Fails(Coupon() with { UsageLimit = -1 }, "UsageLimit");
        Fails(Coupon() with { UsageLimit = 1_000_001 }, "UsageLimit");
        Fails(Coupon() with { CategoryId = 0 }, "CategoryId");
        Fails(Coupon() with { CategoryId = -2 }, "CategoryId");
    }

    /// <summary>רשימת הקופונים: מצב active או inactive בלי תלות באותיות, חיפוש עד 50 תווים, ועד 100 בעמוד.</summary>
    [Fact]
    public void ListQuery_Rules()
    {
        var validator = new AdminCouponQueryParametersValidator();

        Assert.True(validator.Validate(new AdminCouponQueryParameters { State = "ACTIVE", Q = new string('A', 50) }).IsValid);
        Assert.True(validator.Validate(new AdminCouponQueryParameters()).IsValid);
        Assert.Contains(validator.Validate(new AdminCouponQueryParameters { State = "deleted" }).Errors, e => e.PropertyName == "State");
        Assert.Contains(validator.Validate(new AdminCouponQueryParameters { Q = new string('A', 51) }).Errors, e => e.PropertyName == "Q");
        Assert.Contains(validator.Validate(new AdminCouponQueryParameters { PageSize = 101 }).Errors, e => e.PropertyName == "PageSize");
    }

    /// <summary>RowVersion לא תקין (לא Base64 של 8 בתים) נכשל.</summary>
    [Fact]
    public void RowVersion_MustBeValid()
    {
        Assert.True(_validator.Validate(Coupon() with { RowVersion = "AAAAAAAAB9E=" }).IsValid);
        Assert.Contains(_validator.Validate(Coupon() with { RowVersion = "abc" }).Errors, e => e.PropertyName == "RowVersion");
    }
}
