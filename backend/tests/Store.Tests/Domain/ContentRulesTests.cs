using Store.BL.Domain;

namespace Store.Tests.Domain;

/// <summary>כללי התוכן (T-46, D35): קישורים בטוחים וסינון ה-HTML של עמודי התוכן.</summary>
public sealed class ContentRulesTests
{
    /// <summary>רק https מלא או נתיב פנימי; לא http, javascript, data, "//" או רווחים.</summary>
    [Theory]
    [InlineData("https://cdn.example.com/banner.jpg", true)]
    [InlineData("/category/sofas", true)]
    [InlineData("/", true)]
    [InlineData("http://example.com/a.jpg", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:image/png;base64,AAAA", false)]
    [InlineData("//evil.example.com/a.jpg", false)]
    [InlineData("/\\evil.example.com", false)]
    [InlineData("https://exa mple.com", false)]
    [InlineData("sofas", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSafeUrl(string? url, bool expected) => Assert.Equal(expected, ContentRules.IsSafeUrl(url));

    /// <summary>תגיות מותרות וקישורים בטוחים נשארים; סקריפט, אירועים, סגנון, תמונות וקישורי javascript נמחקים.</summary>
    [Fact]
    public void SanitizeHtml_KeepsAllowedAndRemovesTheRest()
    {
        const string html = """
            <h2 style="color:red" onclick="steal()">אודות</h2>
            <p>טקסט <strong>מודגש</strong> <a href="https://example.com" target="_blank">קישור</a>
            <a href="/terms">תקנון</a> <a href="javascript:alert(1)">רע</a> <a href="//evil.example.com">רע</a>
            <a href="/\evil.example.com">רע</a> <a href="\evil.example.com">רע</a></p>
            <script>alert(1)</script><img src="x" onerror="alert(1)"><iframe src="https://evil.example.com"></iframe>
            <ul><li>אחד</li></ul>
            """;

        var clean = ContentRules.SanitizeHtml(html);

        Assert.Contains("<h2>אודות</h2>", clean);
        Assert.Contains("<strong>מודגש</strong>", clean);
        Assert.Contains("<a href=\"https://example.com\">קישור</a>", clean);
        Assert.Contains("<a href=\"/terms\">תקנון</a>", clean);
        Assert.Contains("<li>אחד</li>", clean);
        foreach (var bad in new[] { "script", "onclick", "onerror", "style", "<img", "iframe", "javascript", "target", "evil" })
        {
            Assert.DoesNotContain(bad, clean, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>תוכן בלי טקסט אמיתי (רק תגיות ריקות או סקריפט) נשמר כמחרוזת ריקה, כדי שהעמוד ייחשב ריק.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<p></p><p>&nbsp;</p><br>")]
    [InlineData("<script>alert(1)</script>")]
    public void SanitizeHtml_EmptyContent_ReturnsEmpty(string? html) => Assert.Equal("", ContentRules.SanitizeHtml(html));
}
