using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using Store.DAL;
using Store.DAL.External.Email;

namespace Store.Tests.External;

/// <summary>בדיקות השליחה האמיתית: בניית המייל, בחירת השולח לפי ההגדרות, וזריקה כשהשרת לא זמין (כדי שה-Outbox ינסה שוב).</summary>
public sealed class SmtpEmailSenderTests
{
    private static readonly SmtpOptions Gmail = new()
    {
        Host = "smtp.example.test",
        UserName = "store@example.test",
        Password = "not-a-real-password",
        FromAddress = "store@example.test",
    };

    /// <summary>השולח הוא שם החנות כשאין FromName; הנושא והתוכן בעברית נשמרים כמו שהם, כ-HTML.</summary>
    [Fact]
    public void BuildMessage_UsesTheStoreName_AndKeepsTheHebrewHtml()
    {
        var mime = SmtpEmailSender.BuildMessage(
            new EmailMessage("dana@example.test", "אישור הזמנה 10421", "<p dir=\"rtl\">תודה, דנה</p>"), Gmail, "פיניש");

        var from = Assert.IsType<MailboxAddress>(Assert.Single(mime.From));
        Assert.Equal(("פיניש", "store@example.test"), (from.Name, from.Address));
        Assert.Equal("dana@example.test", Assert.IsType<MailboxAddress>(Assert.Single(mime.To)).Address);
        Assert.Equal("אישור הזמנה 10421", mime.Subject);
        Assert.Equal("<p dir=\"rtl\">תודה, דנה</p>", mime.HtmlBody);

        var named = SmtpEmailSender.BuildMessage(new EmailMessage("a@example.test", "s", "b"), Gmail with { FromName = "פיניש ריהוט" }, "פיניש");
        Assert.Equal("פיניש ריהוט", Assert.IsType<MailboxAddress>(Assert.Single(named.From)).Name);
    }

    /// <summary>ההגדרות כטקסט (למשל בלוג) לא כוללות את הסיסמה.</summary>
    [Fact]
    public void Options_ToString_HidesThePassword()
    {
        var text = Gmail.ToString();
        Assert.DoesNotContain("not-a-real-password", text);
        Assert.Contains("Password = ***", text);
        Assert.DoesNotContain("not-a-real-password", new DalOptions { ConnectionString = null, Smtp = Gmail }.ToString());
    }

    /// <summary>שרת מוגדר = SMTP (גובר על התיקייה); בלי שרת = קבצים; בלי שניהם = אין שולח; שרת בלי כתובת שולח = נכשל בעלייה.</summary>
    [Fact]
    public void AddDal_PicksTheSenderFromTheSettings()
    {
        static IEmailSender? SenderFor(SmtpOptions? smtp, string? folder)
        {
            var services = new ServiceCollection();
            services.AddDal(new DalOptions { ConnectionString = "Server=none", Smtp = smtp, EmailPickupFolder = folder, StoreName = "פיניש" });
            return services.BuildServiceProvider().GetService<IEmailSender>();
        }

        Assert.IsType<SmtpEmailSender>(SenderFor(Gmail, "emails"));
        Assert.IsType<FileEmailSender>(SenderFor(new SmtpOptions(), "emails"));
        Assert.Null(SenderFor(null, null));
        Assert.Throws<InvalidOperationException>(() => SenderFor(Gmail with { FromAddress = "" }, null));
        Assert.Throws<InvalidOperationException>(() => SenderFor(Gmail with { FromAddress = "not an address" }, null));
    }

    /// <summary>שרת שלא עונה: השליחה זורקת (ולא נבלעת), כדי שהמייל יישאר בתור לניסיון נוסף.</summary>
    [Fact]
    public async Task SendAsync_Throws_WhenTheServerIsNotThere()
    {
        // פורט פנוי במחשב: תופסים אותו ומשחררים, כך שאין שם אף שרת.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var sender = new SmtpEmailSender(Gmail with { Host = "127.0.0.1", Port = port, TimeoutSeconds = 5 }, "פיניש");

        await Assert.ThrowsAnyAsync<Exception>(() =>
            sender.SendAsync(new EmailMessage("dana@example.test", "s", "b"), CancellationToken.None));
    }
}
