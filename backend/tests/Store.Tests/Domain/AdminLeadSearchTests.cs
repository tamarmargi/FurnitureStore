using Store.BL.Services.Leads;

namespace Store.Tests.Domain;

/// <summary>פענוח החיפוש ברשימת הפניות (D66): טלפון לפי תחילתו, או חלק מהשם באותיות גדולות.</summary>
public sealed class AdminLeadSearchTests
{
    /// <summary>ספרות, רווחים, מקפים ו-+ הם טלפון; קידומת בינלאומית הופכת ל-0 רק כשיש אחריה ספרה.</summary>
    [Theory]
    [InlineData("050-123", "050123")]
    [InlineData("+972 50 123", "050123")]
    [InlineData("00972501", "0501")]
    [InlineData("9725012", "05012")]
    [InlineData("972", "972")]
    [InlineData("+9", null)]
    [InlineData("+97", null)]
    [InlineData("+972", null)]
    [InlineData("00972", null)]
    [InlineData("- -", null)]
    public void Phone(string q, string? expected)
    {
        var (phone, name) = AdminLeadQueryService.ParseSearch(q);
        Assert.Equal((expected, (string?)null), (phone, name));
    }

    /// <summary>טקסט אחר הוא חלק מהשם, באותיות גדולות; ריק = בלי חיפוש.</summary>
    [Theory]
    [InlineData(" dana ", "DANA")]
    [InlineData("דנה כהן", "דנה כהן")]
    [InlineData("050abc", "050ABC")]
    public void Name(string q, string expected)
    {
        Assert.Equal((null, expected), AdminLeadQueryService.ParseSearch(q));
    }

    /// <summary>בלי טקסט: בלי סינון.</summary>
    [Fact]
    public void Empty()
    {
        Assert.Equal((null, null), AdminLeadQueryService.ParseSearch("   "));
        Assert.Equal((null, null), AdminLeadQueryService.ParseSearch(null));
    }
}
