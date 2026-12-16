using Store.BL.Domain;

namespace Store.Tests.Domain;

/// <summary>תעתיק לכתובת המוצר ולקוד במק"ט של וריאציה (T-42, D39).</summary>
public sealed class TransliterationTests
{
    /// <summary>עברית לאותיות לטיניות, מילים במקפים; אנגלית וספרות נשארות; תווים אחרים מפרידים.</summary>
    [Theory]
    [InlineData("מיטה מרופדת", "mita-mrofdt")]
    [InlineData("ספה תלת מושבית 3", "sfa-tlt-moshbit-3")]
    [InlineData("כיסא PERFECT  פלוס", "kisa-perfect-plos")]
    [InlineData("ארון 4 דלתות!!", "aron-4-dltot")]
    [InlineData("וילון", "vilon")]
    [InlineData("  ---  ", "")]
    [InlineData(null, "")]
    public void ToSlug(string? text, string expected) => Assert.Equal(expected, Transliteration.ToSlug(text));

    /// <summary>Slug ארוך נחתך בגבול של מילה, עד 100 תווים.</summary>
    [Fact]
    public void ToSlug_LongName_CutsAtWord()
    {
        var slug = Transliteration.ToSlug(string.Join(' ', Enumerable.Repeat("שולחן", 40)));

        Assert.True(slug.Length <= Transliteration.MaxGeneratedSlugLength);
        Assert.False(slug.EndsWith('-'));
        Assert.StartsWith("sholchn-sholchn", slug);
    }

    /// <summary>קוד בלי מפרידים, באותיות גדולות, עד 6 תווים.</summary>
    [Theory]
    [InlineData("אפור בהיר", "AFORBH")]
    [InlineData("90/190", "90190")]
    [InlineData("Oak", "OAK")]
    [InlineData("!!", "")]
    public void ToCode(string text, string expected) => Assert.Equal(expected, Transliteration.ToCode(text));
}
