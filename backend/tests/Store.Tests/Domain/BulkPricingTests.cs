using Store.BL.Domain;

namespace Store.Tests.Domain;

/// <summary>חישובי המחיר של פעולות Bulk על מוצרים (T-41, D38): עיגול לשקל שלם, ומבצע שלא עולה על המחיר.</summary>
public sealed class BulkPricingTests
{
    /// <summary>העלאה והורדה באחוזים, מעוגלות לשקל (חצי שקל כלפי מעלה), ולא פחות משקל.</summary>
    [Theory]
    [InlineData(3290, 10, 3619)]
    [InlineData(3290, -10, 2961)]
    [InlineData(1005, 5, 1055)]
    [InlineData(999, -90, 100)]
    [InlineData(1, -90, 1)]
    [InlineData(0, 50, 0)]
    public void ChangePrice(decimal price, decimal percent, decimal expected) =>
        Assert.Equal(expected, BulkPricing.ChangePrice(price, percent));

    /// <summary>תוספת מחיר משתנה באותו אחוז, 0 נשאר 0, ותוספת שלילית ("בלי ידיות") שומרת על הסימן.</summary>
    [Theory]
    [InlineData(150, 10, 165)]
    [InlineData(0, 50, 0)]
    [InlineData(5, -90, 1)]
    [InlineData(-100, 10, -110)]
    public void ChangeDelta(decimal delta, decimal percent, decimal expected) =>
        Assert.Equal(expected, BulkPricing.ChangeDelta(delta, percent));

    /// <summary>מחיר מבצע לפי אחוז הנחה; מחיר זעיר שהעיגול לא מוריד ממנו לא מקבל מבצע.</summary>
    [Theory]
    [InlineData(3290, 20, 2632)]
    [InlineData(4500, 15, 3825)]
    [InlineData(1, 10, null)]
    public void SalePrice(decimal price, decimal discount, int? expected) =>
        Assert.Equal(expected, (int?)BulkPricing.SalePrice(price, discount));
}
