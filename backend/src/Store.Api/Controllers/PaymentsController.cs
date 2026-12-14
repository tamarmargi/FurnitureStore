using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Store.Api.Startup;
using Store.BL.Dtos.Payments;
using Store.BL.Results;
using Store.BL.Services.Payments;

namespace Store.Api.Controllers;

/// <summary>
/// ה-callback שרת-לשרת מנדרים פלוס (R5). פתוח בלי התחברות, ולכן לא סומכים עליו: השירות מאמת כל עסקה מול נדרים
/// פלוס לפני שמסמן הזמנה כשולמה (D14).
/// </summary>
[ApiController]
[Route("api/payments")]
public sealed class PaymentsController(IPaymentCallbackService callbacks) : ControllerBase
{
    /// <summary>
    /// שמות השדות ב-callback. לפי הדוגמאות שבאיפיון; לאמת מול התיעוד הרשמי כשיגיע מנדרים פלוס, ולשנות רק כאן.
    /// </summary>
    internal static class Fields
    {
        public const string TransactionId = "TransactionId";
        public const string Param1 = "Param1";
        public const string Param2 = "Param2";
        public const string Amount = "Amount";

        /// <summary>השדות שנשמרים לתיעוד בעסקה. כל השאר (למשל ספרות כרטיס או תעודת זהות) לא נשמרים.</summary>
        public static readonly string[] Recorded =
            [TransactionId, Param1, Param2, Amount, "Tashlumim", "Confirmation", "Status", "Message", "TransactionTime"];
    }

    /// <summary>
    /// מקבל טופס (form-urlencoded) או JSON. 200 בכל מקרה שטופל, גם כפילות וגם חריגה שנשמרה לטיפול, כדי שנדרים פלוס
    /// לא תשלח שוב; 400 כשחסר מזהה עסקה; 503 כשאי אפשר לאמת את העסקה עכשיו, או כשהנתונים השתנו במקביל, כדי
    /// שתנסה שוב. מוגבל במספר הבקשות לדקה, כי פתוח לכולם וכל בקשה פונה לנדרים פלוס.
    /// </summary>
    [HttpPost("nedarim/callback")]
    [EnableRateLimiting(RateLimitingStartup.PaymentCallbackPolicy)]
    [RequestSizeLimit(16 * 1024)]
    public async Task<IActionResult> NedarimCallback(CancellationToken ct)
    {
        var fields = await ReadFieldsAsync(ct);
        var notification = new PaymentNotification(
            fields.GetValueOrDefault(Fields.TransactionId, ""),
            fields.GetValueOrDefault(Fields.Param1),
            fields.GetValueOrDefault(Fields.Param2),
            decimal.TryParse(fields.GetValueOrDefault(Fields.Amount), NumberStyles.Number, CultureInfo.InvariantCulture, out var amount)
                ? amount
                : null,
            JsonSerializer.Serialize(Fields.Recorded
                .Where(fields.ContainsKey)
                .ToDictionary(name => name, name => fields[name])));

        return await callbacks.HandleAsync(notification, ct) switch
        {
            PaymentCallbackResult.Busy or PaymentCallbackResult.Unverified => Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable, title: "העסקה לא עובדה כרגע. יש לשלוח שוב."),
            PaymentCallbackResult.Paid or PaymentCallbackResult.AlreadyProcessed or PaymentCallbackResult.Recorded => Ok(),
            _ => throw new InvalidOperationException("Unhandled payment callback result."),
        };
    }

    /// <summary>כל השדות כטקסט: מטופס, או משדות הרמה העליונה של אובייקט JSON. גוף ריק או לא תקין = בלי שדות.</summary>
    private async Task<Dictionary<string, string>> ReadFieldsAsync(CancellationToken ct)
    {
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(ct);
            return form.ToDictionary(f => f.Key, f => f.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            using var json = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
            return json.RootElement.ValueKind != JsonValueKind.Object
                ? []
                : json.RootElement.EnumerateObject().ToDictionary(
                    p => p.Name,
                    p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText(),
                    StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
