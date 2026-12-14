using Store.BL.Domain;

namespace Store.Tests.Domain;

/// <summary>בדיקות נרמול מספרי טלפון ישראליים.</summary>
public sealed class PhoneNumbersTests
{
    /// <summary>פורמטים נפוצים מנורמלים לספרות בלבד, עם 0 בהתחלה.</summary>
    [Theory]
    [InlineData("050-123-4567", "0501234567")]
    [InlineData("0501234567", "0501234567")]
    [InlineData("+972 50 123 4567", "0501234567")]
    [InlineData("03-1234567", "031234567")]
    public void Normalize_ValidNumbers(string input, string expected)
    {
        Assert.Equal(expected, PhoneNumbers.Normalize(input));
    }

    /// <summary>מספרים קצרים, ארוכים, או שלא מתחילים ב-0 נדחים.</summary>
    [Theory]
    [InlineData("12345")]
    [InlineData("5012345678")]
    [InlineData("050123456789")]
    [InlineData("")]
    [InlineData(null)]
    public void Normalize_InvalidNumbers_ReturnsNull(string? input)
    {
        Assert.Null(PhoneNumbers.Normalize(input));
    }
}
