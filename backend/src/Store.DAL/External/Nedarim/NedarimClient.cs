using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Store.DAL.External.Nedarim;

/// <summary>
/// המימוש מול השרתים של נדרים פלוס. כל ערך נשלח ב-URL Encode (FormUrlEncodedContent), ושדות טקסט חופשי עוברים ניקוי
/// של "<", ">" ו-"&#", כי השרת דוחה בקשה שנראית כמו HTML. בלוג אין פרטי לקוח ואין מפתחות; את הלוג המובנה של
/// HttpClient מכבים ברישום, כי כתובת ההיסטוריה כוללת את מפתח ה-API.
/// </summary>
public sealed class NedarimClient(HttpClient http, NedarimClientOptions options, ILogger<NedarimClient> logger) : INedarimClient
{
    private const string CreatePath = "/nedarimplus/V6/Files/WebServices/DebitIframe.aspx?Action=CreateTransaction";
    private const string HistoryPath = "/nedarimplus/Reports/Manage3.aspx";

    /// <summary>האם יש מוסד וסיסמת אימות.</summary>
    public bool CanCreateTransactions => options.CanCreateTransactions;

    /// <summary>האם יש מוסד ומפתח API.</summary>
    public bool CanReadHistory => options.CanReadHistory;

    /// <summary>
    /// CreateTransaction: עסקה רגילה (Ragil) בשקלים, בתשלום אחד; את מספר התשלומים (עד 12) הלקוח בוחר בחלון התשלום.
    /// Status=OK עם ID ו-Key = נפתחה; כל תשובה אחרת (גם טקסט שאינו JSON) = Failed עם ההודעה שחזרה.
    /// </summary>
    public async Task<NedarimCreateResult> CreateTransactionAsync(NedarimCreateRequest request, CancellationToken ct)
    {
        if (!options.CanCreateTransactions)
        {
            return new NedarimCreateResult.Failed("Nedarim Plus is not configured.");
        }

        var form = new Dictionary<string, string>
        {
            ["Mosad"] = options.MosadId!.Trim(),
            ["ApiValid"] = options.ApiValid!.Trim(),
            ["PaymentType"] = "Ragil",
            ["Currency"] = "1",
            ["Tashlumim"] = "1",
            ["Amount"] = request.Amount.ToString("0.##", CultureInfo.InvariantCulture),
            ["FirstName"] = Clean(request.FirstName, 50),
            ["LastName"] = Clean(request.LastName, 50),
            ["Street"] = Clean(request.Street, 100),
            ["City"] = Clean(request.City, 100),
            ["Phone"] = new string(request.Phone.Where(char.IsAsciiDigit).Take(20).ToArray()),
            ["Mail"] = Clean(request.Mail, 50),
            ["Comment"] = Clean(request.Comment, 300),
            ["Param2"] = Clean(request.Param2, 100),
            ["AjaxId"] = request.AjaxId,
        };
        if (!string.IsNullOrWhiteSpace(request.CallbackUrl))
        {
            form["CallBack"] = request.CallbackUrl;
        }

        if (!string.IsNullOrWhiteSpace(request.CallbackMailError))
        {
            form["CallBackMailError"] = request.CallbackMailError.Trim();
        }

        try
        {
            using var response = await http.PostAsync(Url(CreatePath), new FormUrlEncodedContent(form), ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var json = TryParseObject(body);
            if (json is { } root
                && Text(root, "Status") is { } status && status.Equals("OK", StringComparison.OrdinalIgnoreCase)
                && Text(root, "ID") is { Length: > 0 } id
                && Text(root, "Key") is { Length: > 0 } key)
            {
                return new NedarimCreateResult.Created(id, key);
            }

            var message = json is { } error ? Text(error, "Message") : null;
            logger.LogWarning("Nedarim Plus did not create a transaction (HTTP {Status}): {Message}",
                (int)response.StatusCode, ForLog(message) ?? "no JSON answer");
            return new NedarimCreateResult.Failed(message ?? $"HTTP {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Nedarim Plus could not be reached to create a transaction");
            return new NedarimCreateResult.Failed("Nedarim Plus is not available.");
        }
    }

    /// <summary>
    /// GetHistoryJson עם LastId ו-MaxId (עד 2000). התשובה היא מערך של עסקאות; אובייקט עם Error (למשל
    /// TOO MANY REQUESTS) או תשובה שאינה JSON = null.
    /// </summary>
    public async Task<IReadOnlyList<NedarimHistoryRow>?> GetHistoryAsync(long? afterId, int max, CancellationToken ct)
    {
        if (!options.CanReadHistory)
        {
            return null;
        }

        var query = new Dictionary<string, string>
        {
            ["Action"] = "GetHistoryJson",
            ["MosadId"] = options.MosadId!.Trim(),
            ["ApiPassword"] = options.ApiPassword!.Trim(),
            ["MaxId"] = Math.Clamp(max, 1, 2000).ToString(CultureInfo.InvariantCulture),
        };
        if (afterId is { } last)
        {
            query["LastId"] = last.ToString(CultureInfo.InvariantCulture);
        }

        try
        {
            var queryString = await new FormUrlEncodedContent(query).ReadAsStringAsync(ct);
            using var response = await http.GetAsync(Url($"{HistoryPath}?{queryString}"), ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            using var json = TryParse(body);
            if (json?.RootElement is not { ValueKind: JsonValueKind.Array } rows)
            {
                var message = json?.RootElement is { ValueKind: JsonValueKind.Object } error ? Text(error, "Message") : null;
                logger.LogWarning("Nedarim Plus history was not returned (HTTP {Status}): {Message}",
                    (int)response.StatusCode, ForLog(message) ?? "no JSON answer");
                return null;
            }

            var result = new List<NedarimHistoryRow>();
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind == JsonValueKind.Object && long.TryParse(Text(row, "TransactionId"), out var id))
                {
                    result.Add(new NedarimHistoryRow(
                        id,
                        Number(row, "Amount") ?? 0,
                        (int)(Number(row, "Tashloumim") ?? 1),
                        Text(row, "Confirmation"),
                        Text(row, "Comments"),
                        Text(row, "CallBackId"),
                        Text(row, "TransactionTime"),
                        (int?)Number(row, "Solek")));
                }
            }

            return result;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Nedarim Plus could not be reached for the transaction history");
            return null;
        }
    }

    /// <summary>
    /// הודעת השגיאה של נדרים פלוס ללוג: עד 120 תווים, בלי כתובות מייל ובלי רצפי ספרות ארוכים (טלפון, ת"ז), שאולי
    /// הועתקו מהבקשה.
    /// </summary>
    public static string? ForLog(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        var safe = System.Text.RegularExpressions.Regex.Replace(message, @"\S+@\S+", "***");
        safe = System.Text.RegularExpressions.Regex.Replace(safe, @"\d{5,}", "***");
        return safe.Length <= 120 ? safe : safe[..120];
    }

    /// <summary>כתובת מלאה מתוך הכתובת הבסיסית שבהגדרות.</summary>
    private Uri Url(string path) => new(options.ApiBaseUrl.TrimEnd('/') + path);

    /// <summary>
    /// טקסט חופשי לנדרים פלוס: בלי "<" ו-">" (מוחלפים בסוגריים דומים) ובלי "&#", שהשרת דוחה; חתוך לאורך המרבי.
    /// </summary>
    internal static string Clean(string? text, int maxLength)
    {
        var value = new StringBuilder((text ?? "").Trim())
            .Replace('<', '‹').Replace('>', '›').Replace("&#", "& #").ToString();
        return value.Length <= maxLength ? value : value[..maxLength];
    }

    /// <summary>JSON שהשורש שלו אובייקט, או null.</summary>
    private static JsonElement? TryParseObject(string body)
    {
        using var json = TryParse(body);
        return json?.RootElement is { ValueKind: JsonValueKind.Object } root ? root.Clone() : null;
    }

    /// <summary>JSON מהתשובה, או null כשהיא טקסט (נדרים פלוס מחזירה לפעמים שגיאה כטקסט).</summary>
    private static JsonDocument? TryParse(string body)
    {
        try
        {
            return string.IsNullOrWhiteSpace(body) ? null : JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>ערך שדה כטקסט (מחרוזת או מספר), בלי רווחים מסביב; null כשאין או ריק.</summary>
    internal static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString()!.Trim(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    /// <summary>ערך שדה כמספר, גם כשהגיע כמחרוזת ("1,234.50"); null כשאינו מספר.</summary>
    internal static decimal? Number(JsonElement element, string name) =>
        Text(element, name) is { } text
        && decimal.TryParse(text.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
}
