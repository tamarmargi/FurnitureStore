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

    /// <summary>
    /// מייל הפנייה לחנות: סוג הפנייה בנושא, פרטי הקשר וקישור למוצר; בפנייה חשודה סימון בנושא ובגוף; ערכים מקודדים.
    /// </summary>
    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public void StoreNewLead_RendersContactAndSpamMark(string spam)
    {
        var payload = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["typeLabel"] = "שאלה על מוצר",
            ["spam"] = spam,
            ["name"] = "<b>דנה</b>",
            ["phone"] = "0501234567",
            ["email"] = "",
            ["productName"] = "מיטה",
            ["productUrl"] = "https://store.test/product/bed",
            ["message"] = "יש במידה 140?",
            ["adminUrl"] = "https://store.test/admin/leads",
        });

        var (subject, body) = EmailTemplates.Render(EmailTemplateNames.StoreNewLead, payload, "חנות");

        Assert.StartsWith(spam == "true" ? "[חשוד כספאם] שאלה על מוצר" : "שאלה על מוצר", subject);
        Assert.Equal(spam == "true", System.Net.WebUtility.HtmlDecode(body).Contains("נכשלה בבדיקת הספאם"));
        var text = System.Net.WebUtility.HtmlDecode(body);
        Assert.Contains("&lt;b&gt;", body);
        Assert.Contains("<b>דנה</b> · 0501234567", text);
        Assert.Contains("href=\"https://store.test/product/bed\"", body);
        Assert.Contains("יש במידה 140?", text);
        Assert.DoesNotContain("עיר:", text);
    }

    /// <summary>
    /// מייל האישור ללקוח: מספר ההזמנה בנושא, שורה לכל פריט, ושורת זמן אספקה רק כשיש ערך. ערכים מקודדים ל-HTML.
    /// </summary>
    [Fact]
    public void OrderConfirmation_RendersItemsAndOptionalLines()
    {
        var payload = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["firstName"] = "<b>שרה</b>",
            ["orderNumber"] = "10421",
            ["items"] = "ארון · צבע: אפור · כמות 1 · 2,500 ₪\nכיסא · כמות 4 · 1,600 ₪",
            ["total"] = "4,350",
            ["leadTime"] = "",
        });

        var (subject, body) = EmailTemplates.Render(EmailTemplateNames.OrderConfirmation, payload, "חנות");

        Assert.Contains("10421", subject);
        var text = System.Net.WebUtility.HtmlDecode(body);
        Assert.Contains("<li>ארון · צבע: אפור · כמות 1 · 2,500 ₪</li>", text);
        Assert.Contains("<li>כיסא · כמות 4 · 1,600 ₪</li>", text);
        Assert.Contains("&lt;b&gt;", body);
        Assert.DoesNotContain("זמן אספקה משוער", body);
        Assert.Contains("חשבונית המס תישלח אלייך במייל נפרד", body);
    }

    /// <summary>ההתראה לחנות: הסכום בנושא, וקישור להזמנה בממשק הניהול.</summary>
    [Fact]
    public void StoreNewOrder_HasTotalAndAdminLink()
    {
        var (subject, body) = EmailTemplates.Render(EmailTemplateNames.StoreNewOrder,
            """{"orderNumber":"10421","total":"4,350","adminUrl":"https://site.test/admin/orders/10421"}""", "חנות");

        Assert.Contains("4,350", subject);
        Assert.Contains("href=\"https://site.test/admin/orders/10421\"", body);
    }

    /// <summary>תבנית לא מוכרת נכשלת, כדי שה-Outbox יסמן אותה ככישלון ולא ישלח מייל ריק.</summary>
    [Fact]
    public void UnknownTemplate_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => EmailTemplates.Render("Nope", "{}", "חנות"));
    }
}
