using Store.BL.Services.Email;

namespace Store.Tests.Email;

/// <summary>בדיקות תבניות המייל: עברית מימין לשמאל, בס"ד, והגנה מהזרקת HTML.</summary>
public sealed class EmailTemplatesTests
{
    /// <summary>מייל קוד האימות בעברית, RTL, עם בס"ד בראש ושם החנות בנושא.</summary>
    [Fact]
    public void TwoFactorCode_IsHebrewRtlWithBsd()
    {
        var (subject, body) = EmailTemplates.Render(EmailTemplateNames.TwoFactorCode,
            """{"name":"דנה","code":"123456"}""", "רהיטי הבית");

        Assert.Contains("רהיטי הבית", subject);
        Assert.Contains("dir=\"rtl\"", body);
        Assert.Contains("בס\"ד", body);
        Assert.Contains("123456", body);
    }

    /// <summary>שם עם תגיות HTML מוצג כטקסט ולא כקוד, כדי שאי אפשר יהיה להזריק קישור או סקריפט למייל.</summary>
    [Fact]
    public void Values_AreHtmlEncoded()
    {
        var (_, body) = EmailTemplates.Render(EmailTemplateNames.PasswordReset,
            """{"name":"<script>alert(1)</script>","url":"https://site.test/reset?a=1&b=\"x\""}""", "חנות");

        Assert.DoesNotContain("<script>", body);
        Assert.Contains("&lt;script&gt;", body);
        Assert.Contains("href=\"https://site.test/reset?a=1&amp;b=&quot;x&quot;\"", body);
    }

    /// <summary>תבנית לא מוכרת נכשלת, כדי שה-Outbox יסמן אותה ככישלון ולא ישלח מייל ריק.</summary>
    [Fact]
    public void UnknownTemplate_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => EmailTemplates.Render("Nope", "{}", "חנות"));
    }
}
