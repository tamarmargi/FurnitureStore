using Store.DAL.Search;

namespace Store.Tests.Domain;

/// <summary>בדיקות נרמול טקסט החיפוש: אותו נרמול לטקסט המוצר ולמה שהלקוח מקליד.</summary>
public sealed class SearchTextNormalizerTests
{
    /// <summary>כתיב מלא וחסר, ניקוד, אותיות גדולות וסימנים מנורמלים לאותה צורה.</summary>
    [Theory]
    [InlineData("וונציה", "ונציה")]
    [InlineData("מיטת קומתיים", "מיטת קומתים")]
    [InlineData("שִׁדָּה", "שדה")]
    [InlineData("BR-1042", "br 1042")]
    [InlineData("  ספה   \"נוער\"  ", "ספה נוער")]
    public void Normalize_UnifiesSpelling(string input, string expected)
    {
        Assert.Equal(expected, SearchTextNormalizer.Normalize(input));
    }

    /// <summary>המילים לחיפוש: בלי כפילויות, עד 6, ורק אותיות וספרות (אין תחביר של Full-Text).</summary>
    [Fact]
    public void Words_AreDistinctLimitedAndSafe()
    {
        var words = SearchTextNormalizer.Words("ספה ספה \"OR\" * מיטה א ב ג ד ה");

        Assert.Equal(["ספה", "or", "מיטה", "א", "ב", "ג"], words);
        Assert.All(words, w => Assert.True(w.All(char.IsLetterOrDigit)));
    }

    /// <summary>טקסט ריק או רק סימנים: בלי מילים.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("!!! ---")]
    public void Words_EmptyForNoLettersOrDigits(string? input)
    {
        Assert.Empty(SearchTextNormalizer.Words(input));
    }
}
