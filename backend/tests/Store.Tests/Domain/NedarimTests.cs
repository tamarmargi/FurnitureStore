using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Store.BL.Services.Payments;
using Store.DAL.External.Nedarim;
using Store.Tests.Integration;

namespace Store.Tests.Domain;

/// <summary>
/// נדרים פלוס בלי שרת (D82): אימות חתימת ה-callback, תרגום ה-JSON של חלון התשלום, והלקוח מול שרת מדומה — פתיחת עסקה
/// (שדות, ניקוי תווים שנדחים, שגיאות) והיסטוריית העסקאות.
/// </summary>
public sealed class NedarimTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);
    private static readonly IPAddress NedarimIp = IPAddress.Parse("18.196.146.117");

    /// <summary>הגדרות עם מפתח החתימה של הבדיקות.</summary>
    private static NedarimPaymentOptions Signed() => new() { WebhookSecrets = [NedarimCallbacks.Secret] };

    /// <summary>חתימה תקינה על הגוף כמו שהתקבל.</summary>
    private static (byte[] Body, string Timestamp, string Signature) SignedBody(string json, DateTimeOffset at)
    {
        var timestamp = at.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        return (Encoding.UTF8.GetBytes(json), timestamp, "v1=" + NedarimCallbacks.Sign(NedarimCallbacks.Secret, timestamp, json));
    }

    /// <summary>
    /// חתימה תקינה מתקבלת (גם מכתובת לא מוכרת, וגם כשמפתח ישן נשאר לצד חדש); שינוי בייט אחד בגוף, מפתח אחר, חתימה חסרה
    /// או חותמת זמן מחוץ לחלון של 5 דקות — נדחים.
    /// </summary>
    [Fact]
    public void Signature_ValidOnlyForTheExactBodyAndTime()
    {
        const string json = """{"Status":"OK","ID":"123"}""";
        var (body, ts, sig) = SignedBody(json, Now.AddMinutes(-4));
        var rotating = new NedarimPaymentOptions { WebhookSecrets = ["whsec_" + new string('a', 64), NedarimCallbacks.Secret] };

        Assert.Equal(CallbackCheck.Signed, NedarimCallbackVerifier.Check(Signed(), body, ts, sig, null, Now));
        Assert.Equal(CallbackCheck.Signed, NedarimCallbackVerifier.Check(rotating, body, ts, sig, IPAddress.Loopback, Now));
        Assert.Equal(CallbackCheck.BadSignature,
            NedarimCallbackVerifier.Check(Signed(), Encoding.UTF8.GetBytes(json.Replace("123", "124")), ts, sig, null, Now));
        Assert.Equal(CallbackCheck.BadSignature, NedarimCallbackVerifier.Check(
            new NedarimPaymentOptions { WebhookSecrets = ["whsec_" + new string('b', 64)] }, body, ts, sig, null, Now));
        Assert.Equal(CallbackCheck.MissingSignature, NedarimCallbackVerifier.Check(Signed(), body, null, null, NedarimIp, Now));
        Assert.Equal(CallbackCheck.StaleTimestamp, NedarimCallbackVerifier.Check(Signed(), body, ts, sig, null, Now.AddMinutes(2)));
    }

    /// <summary>
    /// בלי מפתח: כשחתימה חובה (ברירת המחדל) הכול נדחה; כשהיא כבויה (מוסד הבדיקות) מתקבל רק מכתובות נדרים פלוס, גם
    /// בצורת IPv6 ממופה.
    /// </summary>
    [Fact]
    public void WithoutSecret_OnlyTrustedIpsWhenSignatureIsOff()
    {
        var body = Encoding.UTF8.GetBytes("{}");
        var testMosad = new NedarimPaymentOptions { RequireSignature = false };

        Assert.Equal(CallbackCheck.MissingSignature, NedarimCallbackVerifier.Check(new NedarimPaymentOptions(), body, null, null, NedarimIp, Now));
        Assert.Equal(CallbackCheck.TrustedSource, NedarimCallbackVerifier.Check(testMosad, body, null, null, NedarimIp, Now));
        Assert.Equal(CallbackCheck.TrustedSource, NedarimCallbackVerifier.Check(testMosad, body, null, null, NedarimIp.MapToIPv6(), Now));
        Assert.Equal(CallbackCheck.UntrustedSource, NedarimCallbackVerifier.Check(testMosad, body, null, null, IPAddress.Loopback, Now));
        Assert.Equal(CallbackCheck.UntrustedSource, NedarimCallbackVerifier.Check(testMosad, body, null, null, null, Now));
    }

    /// <summary>
    /// תשלום מוצלח: מזהה ההיסטוריה, העסקה מהגוף (החתום; הכתובת רק כשבגוף אין מזהה, ומזהה שונה בכתובת מבטל את ההתאמה),
    /// סכום כמחרוזת עם פסיק, מספר תשלומים, אישור וטוקן. שם, תעודת זהות וספרות כרטיס לא נשמרים ב-RawPayload.
    /// </summary>
    [Fact]
    public void Parser_ReadsPaymentWindowResult()
    {
        var body = Encoding.UTF8.GetBytes("""
            {"Status":"OK","ID":98765,"TransactionId":"C-1","CreatedTransactionId":"C-1","Amount":"1,234.50",
             "Tashloumim":"3","Confirmation":"0012345","Param2":"abc","LastNum":"4580","Zeout":"123456789","ClientName":"שרה"}
            """);
        var noId = Encoding.UTF8.GetBytes("""{"Status":"OK","ID":"5","Amount":"10","Confirmation":"1"}""");

        var same = NedarimCallbackParser.Parse(body, "C-1")!;

        Assert.Equal(("98765", "C-1", true, 1234.50m, 3, "abc", "0012345", false),
            (same.HistoryId, same.CreatedId, same.Approved, same.Amount, same.Installments, same.Param2, same.Confirmation, same.Temporary));
        Assert.Equal("C-1", NedarimCallbackParser.Parse(body, "[ID]")!.CreatedId);
        Assert.Null(NedarimCallbackParser.Parse(body, "C-9")!.CreatedId);
        Assert.Equal("C-7", NedarimCallbackParser.Parse(noId, "C-7")!.CreatedId);
        Assert.DoesNotContain("4580", same.RawPayload);
        Assert.DoesNotContain("123456789", same.RawPayload);
        Assert.DoesNotContain("שרה", same.RawPayload);
    }

    /// <summary>OK בלי מספר אישור = עסקה זמנית, חוץ מביט והעברה בקליק (שאין בהם אישור של חברת אשראי).</summary>
    [Fact]
    public void Parser_TemporaryWithoutConfirmation()
    {
        byte[] Body(string method) => Encoding.UTF8.GetBytes($$"""{"Status":"OK","ID":"5","Amount":"10","PaymentMethod":"{{method}}"}""");

        Assert.True(NedarimCallbackParser.Parse(Body("Card"), "C-1")!.Temporary);
        Assert.True(NedarimCallbackParser.Parse(Body("GooglePay"), "C-1")!.Temporary);
        Assert.False(NedarimCallbackParser.Parse(Body("Bit"), "C-1")!.Temporary);
        Assert.False(NedarimCallbackParser.Parse(Body("DigitalTransfer"), "C-1")!.Temporary);
    }

    /// <summary>זמן החיוב מההיסטוריה (שעון ישראל) ל-UTC; פורמט אחר = null. ההערה של האתר רק בדיוק "הזמנה N".</summary>
    [Fact]
    public void Reconciliation_ParsesTimeAndExactComment()
    {
        Assert.Equal(new DateTime(2026, 12, 29, 8, 30, 0), PaymentReconciliationService.ChargedAtUtc("29/12/2026 10:30:00"));
        Assert.Equal(new DateTime(2026, 7, 1, 7, 0, 0), PaymentReconciliationService.ChargedAtUtc("01/07/2026 10:00:00"));
        Assert.Null(PaymentReconciliationService.ChargedAtUtc("2026-12-29"));

        NedarimHistoryRow Row(string? comments) => new(1, 10, 1, "1", comments, null);
        Assert.Equal(123, PaymentReconciliationService.OrderNumberOf(Row(" הזמנה 123 ")));
        Assert.Null(PaymentReconciliationService.OrderNumberOf(Row("הזמנה 3 כיסאות")));
        Assert.Null(PaymentReconciliationService.OrderNumberOf(Row("תרומה, הזמנה 5")));
        Assert.Null(PaymentReconciliationService.OrderNumberOf(Row(null)));
    }

    /// <summary>הודעת שגיאה של נדרים פלוס ללוג: בלי מיילים ובלי מספרים ארוכים, ועד 120 תווים.</summary>
    [Fact]
    public void ErrorMessageForLog_HasNoPersonalDetails()
    {
        Assert.Equal("טלפון *** ומייל *** לא תקינים", NedarimClient.ForLog("טלפון 0501234567 ומייל sara@example.com לא תקינים"));
        Assert.Equal(120, NedarimClient.ForLog(new string('א', 300))!.Length);
        Assert.Null(NedarimClient.ForLog(" "));
    }

    /// <summary>ניסיון שנכשל = Approved false עם קוד ללוג; עדכון כללי של המוסד (בלי Status) וגוף שאינו JSON = null.</summary>
    [Fact]
    public void Parser_FailedAttemptAndOtherBodies()
    {
        var failed = Encoding.UTF8.GetBytes("""{"Status":"Error","Message":"סורב","ErrorCode":"005","BackMessage":"NEED CAPTCHA"}""");

        Assert.False(NedarimCallbackParser.Parse(failed, "C-1")!.Approved);
        Assert.Equal("NEED CAPTCHA", NedarimCallbackParser.FailureCode(failed));
        Assert.Null(NedarimCallbackParser.Parse(Encoding.UTF8.GetBytes("""{"TransactionId":"1","Amount":"5"}"""), null));
        Assert.Null(NedarimCallbackParser.Parse(Encoding.UTF8.GetBytes("not json"), null));
    }

    /// <summary>שרת מדומה: שומר את הבקשה האחרונה ומחזיר תשובה קבועה (או זורק).</summary>
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond(request);
        }
    }

    /// <summary>לקוח מול השרת המדומה, עם פרטי מוסד.</summary>
    private static NedarimClient Client(FakeHandler handler, string? apiPassword = "npk_test") =>
        new(new HttpClient(handler), new NedarimClientOptions { MosadId = "1234567", ApiValid = "valid", ApiPassword = apiPassword },
            NullLogger<NedarimClient>.Instance);

    /// <summary>בקשת פתיחה לדוגמה, עם תווים שנדרים פלוס דוחה.</summary>
    private static NedarimCreateRequest Request(string callback = "https://store.test/cb?created=[ID]") =>
        new(1490.5m, "שרה <b>", "כהן", "050-123-4567", "sara@example.com", "רבי עקיבא 10", "בני ברק", "הזמנה 100&#1",
            "nonce", callback, null, "100-x");

    /// <summary>
    /// פתיחה מוצלחת: POST לכתובת CreateTransaction עם המוסד, Ragil, תשלום אחד, הסכום בפורמט קבוע, טלפון בספרות, וטקסט
    /// בלי "<", ">" ו-"&#"; התשובה מחזירה מזהה ומפתח. בלי כתובת callback לא נשלח השדה CallBack.
    /// </summary>
    [Fact]
    public async Task Create_SendsFieldsAndReadsIdAndKey()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":"OK","ID":"5551","Key":"a8Kq2ZpL"}"""),
        });

        var result = await Client(handler).CreateTransactionAsync(Request(), CancellationToken.None);

        Assert.Equal(new NedarimCreateResult.Created("5551", "a8Kq2ZpL"), result);
        Assert.Equal(HttpMethod.Post, handler.Last!.Method);
        Assert.Equal("https://matara.pro/nedarimplus/V6/Files/WebServices/DebitIframe.aspx?Action=CreateTransaction",
            handler.Last.RequestUri!.ToString());
        var form = System.Web.HttpUtility.ParseQueryString(handler.LastBody!);
        Assert.Equal(("1234567", "valid", "Ragil", "1", "1490.5", "0501234567"),
            (form["Mosad"], form["ApiValid"], form["PaymentType"], form["Tashlumim"], form["Amount"], form["Phone"]));
        Assert.Equal(("שרה ‹b›", "הזמנה 100& #1", "https://store.test/cb?created=[ID]"),
            (form["FirstName"], form["Comment"], form["CallBack"]));

        await Client(handler).CreateTransactionAsync(Request(callback: ""), CancellationToken.None);
        Assert.Null(System.Web.HttpUtility.ParseQueryString(handler.LastBody!)["CallBack"]);
    }

    /// <summary>שגיאה מנדרים פלוס (JSON או טקסט), שרת שלא עונה, או בלי פרטי מוסד — Failed, בלי חריגה.</summary>
    [Fact]
    public async Task Create_FailuresDoNotThrow()
    {
        var error = Client(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":"Error","Message":"סיסמת אימות לא תואמת"}"""),
        }));
        var text = Client(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("Server error"),
        }));
        var down = Client(new FakeHandler(_ => throw new HttpRequestException("down")));
        var unconfigured = new NedarimClient(new HttpClient(new FakeHandler(_ => throw new InvalidOperationException())),
            new NedarimClientOptions(), NullLogger<NedarimClient>.Instance);

        Assert.Equal(new NedarimCreateResult.Failed("סיסמת אימות לא תואמת"), await error.CreateTransactionAsync(Request(), CancellationToken.None));
        Assert.IsType<NedarimCreateResult.Failed>(await text.CreateTransactionAsync(Request(), CancellationToken.None));
        Assert.IsType<NedarimCreateResult.Failed>(await down.CreateTransactionAsync(Request(), CancellationToken.None));
        Assert.IsType<NedarimCreateResult.Failed>(await unconfigured.CreateTransactionAsync(Request(), CancellationToken.None));
        Assert.False(unconfigured.CanCreateTransactions);
    }

    /// <summary>
    /// היסטוריה: GET עם LastId ו-MaxId (עד 2000) ומפתח ה-API; מספרים כמחרוזת או כמספר. שגיאה (מכסה), ובלי מפתח API — null.
    /// </summary>
    [Fact]
    public async Task History_ParsesRowsAndErrors()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                [{"TransactionId":"501","Amount":"1490.50","Tashloumim":"3","Confirmation":"0012345","Comments":"הזמנה 100","CallBackId":"100",
                  "TransactionTime":"29/12/2026 10:30:00","Solek":"2"},
                 {"TransactionId":502,"Amount":0,"Tashloumim":1,"Confirmation":"","Comments":"","CallBackId":""}]
                """),
        });
        var quota = Client(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"Status":"Error","Message":"TOO MANY REQUESTS"}"""),
        }));

        var rows = await Client(handler).GetHistoryAsync(500, 5000, CancellationToken.None);

        Assert.Equal(
            [new NedarimHistoryRow(501, 1490.50m, 3, "0012345", "הזמנה 100", "100", "29/12/2026 10:30:00", 2),
             new NedarimHistoryRow(502, 0, 1, null, null, null)],
            rows!);
        var query = System.Web.HttpUtility.ParseQueryString(handler.Last!.RequestUri!.Query);
        Assert.Equal(("GetHistoryJson", "1234567", "npk_test", "500", "2000"),
            (query["Action"], query["MosadId"], query["ApiPassword"], query["LastId"], query["MaxId"]));
        Assert.Null(await quota.GetHistoryAsync(null, 10, CancellationToken.None));
        Assert.Null(await Client(handler, apiPassword: null).GetHistoryAsync(null, 10, CancellationToken.None));
    }
}
