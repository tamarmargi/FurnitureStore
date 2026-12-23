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
            """{"name":"דנה","code":"123456"}""", new EmailStore("רהיטי הבית"));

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
            """{"name":"<script>alert(1)</script>","url":"https://site.test/reset?a=1&b=\"x\""}""", new EmailStore("חנות"));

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

        var (subject, body) = EmailTemplates.Render(EmailTemplateNames.StoreNewLead, payload, new EmailStore("חנות"));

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

        var (subject, body) = EmailTemplates.Render(EmailTemplateNames.OrderConfirmation, payload, new EmailStore("חנות"));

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
            """{"orderNumber":"10421","total":"4,350","adminUrl":"https://site.test/admin/orders/10421"}""", new EmailStore("חנות"));

        Assert.Contains("4,350", subject);
        Assert.Contains("href=\"https://site.test/admin/orders/10421\"", body);
    }

    /// <summary>תבנית לא מוכרת נכשלת, כדי שה-Outbox יסמן אותה ככישלון ולא ישלח מייל ריק.</summary>
    [Fact]
    public void UnknownTemplate_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => EmailTemplates.Render("Nope", "{}", new EmailStore("חנות")));
    }

    private static readonly EmailStore Shop = new("פיניש", "03-123 4567", "הרצל 1, בני ברק", "א׳–ה׳ 10:00–20:00\nו׳ 09:00–13:00", "https://finish.test/",
        "shop@finish.test");

    /// <summary>
    /// מיילים ללקוחות מסתיימים בפרטי החנות (D69): טלפון לחיוג, כתובת אולם התצוגה, שעות הפתיחה שורה-שורה וקישור לאתר.
    /// </summary>
    [Theory]
    [InlineData(EmailTemplateNames.OrderConfirmation)]
    [InlineData(EmailTemplateNames.PasswordReset)]
    [InlineData(EmailTemplateNames.EmailChange)]
    [InlineData(EmailTemplateNames.EmailChanged)]
    public void CustomerEmails_EndWithStoreDetails(string template)
    {
        var (_, body) = EmailTemplates.Render(template, """{"name":"דנה","url":"https://finish.test/x"}""", Shop);

        Assert.Contains("href=\"tel:031234567\"", body);
        Assert.Contains("03-123 4567", body);
        Assert.Contains("href=\"mailto:shop@finish.test\"", body);
        Assert.Contains(", כתבו לנו ל-", body);
        Assert.Contains(", או בואו לאולם התצוגה בהרצל 1, בני ברק", body);
        Assert.Contains("שעות פתיחה:<br>א׳–ה׳ 10:00–20:00<br>ו׳ 09:00–13:00", System.Net.WebUtility.HtmlDecode(body));
        Assert.Contains("href=\"https://finish.test\"", body);
        Assert.True(body.IndexOf("צוות פיניש", StringComparison.Ordinal) < body.IndexOf("יש שאלה?", StringComparison.Ordinal));
    }

    /// <summary>מיילים לחנות ולמנהלים נשארים בלי פרטי החנות.</summary>
    [Theory]
    [InlineData(EmailTemplateNames.StoreNewOrder)]
    [InlineData(EmailTemplateNames.StoreNewLead)]
    [InlineData(EmailTemplateNames.TwoFactorCode)]
    [InlineData(EmailTemplateNames.AdminInvite)]
    public void StoreAndAdminEmails_HaveNoStoreDetails(string template)
    {
        var (_, body) = EmailTemplates.Render(template, "{}", Shop);

        Assert.DoesNotContain("יש שאלה?", body);
        Assert.DoesNotContain("tel:", body);
    }

    /// <summary>פרט שלא מולא לא מוצג; בלי פרטים — רק הקישור לאתר; בלי כלום — אין תחתית. ערכים מקודדים ל-HTML.</summary>
    [Fact]
    public void StoreFooter_LeavesOutWhatIsMissing_AndEncodes()
    {
        var phoneOnly = EmailTemplates.StoreFooter(new EmailStore("פיניש", Phone: "050-1234567", SiteUrl: "https://finish.test"));
        Assert.Contains("יש שאלה? התקשרו אלינו ל-", phoneOnly);
        Assert.DoesNotContain("אולם התצוגה", phoneOnly);
        Assert.DoesNotContain("שעות פתיחה", phoneOnly);

        var addressOnly = EmailTemplates.StoreFooter(new EmailStore("פיניש", Address: "<b>רחוב</b>"));
        Assert.Contains("יש שאלה? בואו לאולם התצוגה ב&lt;b&gt;רחוב&lt;/b&gt;.", addressOnly);

        var siteOnly = EmailTemplates.StoreFooter(new EmailStore("פיניש", SiteUrl: "https://finish.test"));
        Assert.DoesNotContain("יש שאלה?", siteOnly);
        Assert.Contains(">finish.test</a>", siteOnly);

        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", SiteUrl: "javascript:alert(1)")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", SiteUrl: "https://")));
        Assert.Contains("href=\"tel:*2580\"", EmailTemplates.StoreFooter(new EmailStore("פיניש", Phone: "*2580")));
    }

    /// <summary>מייל החנות בתחתית (D71): קישור לכתיבה, בין הטלפון לכתובת; מייל עם תווים לא בטוחים לקישור לא מוצג.</summary>
    [Fact]
    public void StoreFooter_ShowsTheStoreEmail_OnlyWhenSafe()
    {
        Assert.Contains("יש שאלה? כתבו לנו ל-<a href=\"mailto:shop@finish.test\" dir=\"ltr\">shop@finish.test</a>.",
            EmailTemplates.StoreFooter(new EmailStore("פיניש", Email: " shop@finish.test ")));
        Assert.Contains("dir=\"ltr\">050</a>, או כתבו לנו ל-",
            EmailTemplates.StoreFooter(new EmailStore("פיניש", Phone: "050", Email: "a@b.test")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", Email: "a@b.test?bcc=x@y.test")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", Email: "a@b.test,c@d.test")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", Email: "a@b.test;c@d.test")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", Email: "a\u200F@b.test")));
        Assert.Equal("", EmailTemplates.StoreFooter(new EmailStore("פיניש", Email: "\"><script>@x.test")));
    }
}
