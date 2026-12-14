using Store.BL.Dtos.Catalog;
using Store.BL.Validation;

namespace Store.Tests.Validation;

/// <summary>בדיקות הפרמטרים של רשימת המוצרים: ערכים לא תקינים נדחים לפני שמגיעים למסד.</summary>
public sealed class ProductQueryParametersValidatorTests
{
    private readonly ProductQueryParametersValidator _validator = new();

    /// <summary>מחזיר את שמות השדות שנכשלו.</summary>
    private List<string> Errors(ProductQueryParameters parameters) =>
        _validator.Validate(parameters).Errors.Select(e => e.PropertyName).Distinct().ToList();

    /// <summary>פרמטרים תקינים, כולל כל סוגי מסנני המאפיינים.</summary>
    [Fact]
    public void ValidParameters_Pass()
    {
        var parameters = new ProductQueryParameters
        {
            Category = "bedroom/separate-beds",
            PriceMin = 1000,
            PriceMax = 6000,
            Attr = ["color:12,mattress_size:3", "sofa_bed:true", "firmness:3-6", "seats:-4"],
            Brand = [1, 2],
            Sort = "price",
            Dir = "desc",
            PageSize = 48,
        };

        Assert.Empty(Errors(parameters));
    }

    /// <summary>גודל עמוד מעל 48 (למשל 500) נדחה.</summary>
    [Fact]
    public void PageSize500_Fails() => Assert.Contains("PageSize", Errors(new ProductQueryParameters { PageSize = 500 }));

    /// <summary>מיון או כיוון שלא ברשימה נדחים.</summary>
    [Theory]
    [InlineData("cheapest", null, "Sort")]
    [InlineData("price", "up", "Dir")]
    public void UnknownSortOrDirection_Fails(string sort, string? dir, string field) =>
        Assert.Contains(field, Errors(new ProductQueryParameters { Sort = sort, Dir = dir }));

    /// <summary>טווח מחיר הפוך או שלילי נדחה.</summary>
    [Theory]
    [InlineData(5000, 1000, "PriceMax")]
    [InlineData(-1, null, "PriceMin")]
    public void InvalidPriceRange_Fails(int? min, int? max, string field) =>
        Assert.Contains(field, Errors(new ProductQueryParameters { PriceMin = min, PriceMax = max }));

    /// <summary>מסנני מאפיינים בפורמט שגוי נדחים, כולל ניסיון להעביר SQL.</summary>
    [Theory]
    [InlineData("color")]
    [InlineData("color:")]
    [InlineData("Color:12")]
    [InlineData("firmness:-")]
    [InlineData("color:12;DROP TABLE Products")]
    public void MalformedAttr_Fails(string attr) =>
        Assert.Contains("Attr", Errors(new ProductQueryParameters { Attr = [attr] }));

    /// <summary>נתיב קטגוריה עם תווים לא חוקיים נדחה.</summary>
    [Theory]
    [InlineData("Bedroom")]
    [InlineData("bedroom/")]
    [InlineData("../admin")]
    public void MalformedCategory_Fails(string category) =>
        Assert.Contains("Category", Errors(new ProductQueryParameters { Category = category }));
}
