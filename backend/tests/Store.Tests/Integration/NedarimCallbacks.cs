using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Store.BL.Dtos.Orders;

namespace Store.Tests.Integration;

/// <summary>
/// שליחת callback כמו נדרים פלוס (D82): JSON בפורמט של חלון התשלום, חתום ב-HMAC-SHA256 עם המפתח שהבדיקות מגדירות.
/// </summary>
public static class NedarimCallbacks
{
    /// <summary>מפתח החתימה בבדיקות (Nedarim:WebhookSecrets:0).</summary>
    public const string Secret = "whsec_0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>חתימה של נדרים פלוס: הקסה קטנה של HMAC-SHA256 על timestamp + "." + body.</summary>
    public static string Sign(string secret, string timestamp, string body) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}")));

    /// <summary>שולח גוף JSON חתום (או בלי חתימה כש-secret = null), עם created בכתובת אם ניתן.</summary>
    public static Task<HttpResponseMessage> SendAsync(HttpClient client, object body, string? created = null,
        string? secret = Secret, long? timestamp = null)
    {
        var json = JsonSerializer.Serialize(body);
        var request = new HttpRequestMessage(HttpMethod.Post,
            "/api/payments/nedarim/callback" + (created is null ? "" : $"?created={Uri.EscapeDataString(created)}"))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (secret is not null)
        {
            var stamp = (timestamp ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds()).ToString(CultureInfo.InvariantCulture);
            request.Headers.Add("X-Nedarim-Timestamp", stamp);
            request.Headers.Add("X-Nedarim-Signature", "v1=" + Sign(secret, stamp, json));
        }

        return client.SendAsync(request);
    }

    /// <summary>העסקה שנפתחה להזמנה והטוקן שלה, מהמסד.</summary>
    public static async Task<(string CreatedId, string Nonce)> PaymentOfAsync(ApiFixture fixture, CheckoutDto checkout)
    {
        await using var db = fixture.CreateDbContext();
        var order = await db.Orders.AsNoTracking().SingleAsync(o => o.PublicToken == checkout.PublicToken);
        return (order.PaymentTransactionId!, order.PaymentNonce.ToString("N"));
    }

    /// <summary>
    /// גוף של תשלום מוצלח בחלון התשלום, לפי ההזמנה, עם שינויים אופציונליים. LastNum נשלח כדי לבדוק שאינו נשמר.
    /// </summary>
    public static object Success(string createdId, string nonce, decimal amount, string? historyId = null, int installments = 1) =>
        new Dictionary<string, string>
        {
            ["Status"] = "OK",
            ["ID"] = historyId ?? NewHistoryId(),
            ["CreatedTransactionId"] = createdId,
            ["Confirmation"] = "0123456",
            ["LastNum"] = "4580",
            ["Amount"] = amount.ToString(CultureInfo.InvariantCulture),
            ["Tashloumim"] = installments.ToString(CultureInfo.InvariantCulture),
            ["Param2"] = nonce,
            ["PaymentMethod"] = "Card",
        };

    /// <summary>מזהה עסקה חדש בהיסטוריה (מספר, כמו בנדרים פלוס).</summary>
    public static string NewHistoryId() =>
        Random.Shared.NextInt64(1_000_000_000, 9_000_000_000).ToString(CultureInfo.InvariantCulture);

    /// <summary>תשלום מוצלח על ההזמנה, בסכום שלה (או בסכום אחר).</summary>
    public static async Task<HttpResponseMessage> PayAsync(ApiFixture fixture, CheckoutDto checkout, decimal? amount = null,
        string? historyId = null, int installments = 1)
    {
        var (created, nonce) = await PaymentOfAsync(fixture, checkout);
        return await SendAsync(fixture.Factory.CreateClient(), Success(created, nonce, amount ?? checkout.Total, historyId, installments),
            created);
    }
}
