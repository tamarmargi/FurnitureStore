using Store.BL.Domain;

namespace Store.Tests.Domain;

/// <summary>בדיקות תיקון שגיאות הכתיב בחיפוש (F02).</summary>
public sealed class SearchSpellingTests
{
    private static readonly HashSet<string> Vocabulary =
        SearchSpelling.VocabularyOf(["שולחן קמילו 120", "כסא אלמוג", "ספה נוער ונציה", "מיטה מרופדת"]);

    /// <summary>אות חסרה, אות מיותרת, אות שגויה ושתי אותיות שהתחלפו מתוקנות למילה הקרובה במילון.</summary>
    [Theory]
    [InlineData("קמלו", "קמילו")]
    [InlineData("כסא אלמוגג", "כסא אלמוג")]
    [InlineData("מיטה מרופבת", "מיטה מרופדת")]
    [InlineData("שולחנ קמילו", "שולחן קמילו")]
    [InlineData("נוצער", "נוער")]
    public void Correct_FixesBasicTypos(string search, string expected)
    {
        Assert.Equal(expected, SearchSpelling.Correct(search, Vocabulary));
    }

    /// <summary>אין מה לתקן: מילים שכבר במילון, מילה רחוקה מדי, מילה קצרה, מספרים וחיפוש ריק.</summary>
    [Theory]
    [InlineData("כסא אלמוג")]
    [InlineData("מקרר")]
    [InlineData("מט")]
    [InlineData("12345")]
    [InlineData("")]
    public void Correct_ReturnsNull_WhenNothingToFix(string search)
    {
        Assert.Null(SearchSpelling.Correct(search, Vocabulary));
    }

    /// <summary>המרחק סופר הוספה, מחיקה, החלפה, והחלפת שתי אותיות סמוכות כשגיאה אחת.</summary>
    [Theory]
    [InlineData("קמילו", "קמילו", 0)]
    [InlineData("קמלו", "קמילו", 1)]
    [InlineData("קמילו", "קימלו", 1)]
    [InlineData("שולחן", "שולכנ", 2)]
    public void Distance_CountsEdits(string a, string b, int expected)
    {
        Assert.Equal(expected, SearchSpelling.Distance(a, b));
    }
}
