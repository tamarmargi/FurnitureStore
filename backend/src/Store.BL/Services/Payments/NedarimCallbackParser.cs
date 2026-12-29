using System.Globalization;
using System.Text.Json;
using Store.BL.Dtos.Payments;

namespace Store.BL.Services.Payments;

/// <summary>
/// מתרגם callback של חלון התשלום (D82) מהפורמט של נדרים פלוס: אותו JSON כמו TransactionResponse — Status (OK / Error),
/// ID (מזהה העסקה בהיסטוריה), CreatedTransactionId / TransactionId (העסקה שהאתר פתח), Amount, Tashloumim, Confirmation,
/// Param2. עדכון ה-Webhook הכללי של המוסד (בלי Status, ובלי פרטי ההזמנה) לא מתורגם: חלון התשלום שולח callback משלו.
/// </summary>
public static class NedarimCallbackParser
{
    /// <summary>השדות שנשמרים בעסקה לתיעוד. כל השאר (שם, תעודת זהות, ספרות כרטיס, תוקף) לא נשמרים.</summary>
    private static readonly string[] Recorded =
        ["ID", "CreatedTransactionId", "TransactionId", "Status", "Amount", "Tashloumim", "Confirmation", "PaymentMethod",
         "Param2", "TransactionTime", "ErrorCode", "BackMessage"];

    /// <summary>
    /// null כשהגוף אינו אובייקט JSON, או כשזה עדכון ה-Webhook הכללי של המוסד. createdFromUrl = מה שנדרים פלוס שמה
    /// במקום [ID] בכתובת; משמש רק כשבגוף אין מזהה, ומזהה שונה בכתובת מבטל את ההתאמה להזמנה.
    /// </summary>
    public static PaymentNotification? Parse(ReadOnlySpan<byte> body, string? createdFromUrl)
    {
        JsonDocument json;
        try
        {
            json = JsonDocument.Parse(body.ToArray());
        }
        catch (JsonException)
        {
            return null;
        }

        using (json)
        {
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "Status") is not { } status)
            {
                return null;
            }

            // החתימה מכסה רק את הגוף, ולכן המזהה שבגוף קובע. מזהה בכתובת ששונה ממנו = לא ברור לאיזו הזמנה העסקה שייכת:
            // בלי מזהה, והעסקה נרשמת לטיפול (NoMatchingOrder).
            var fromBody = Text(root, "CreatedTransactionId") ?? Text(root, "TransactionId");
            var fromUrl = string.IsNullOrWhiteSpace(createdFromUrl) || createdFromUrl.Contains('[') ? null : createdFromUrl.Trim();
            var created = fromBody is null ? fromUrl : fromUrl is null || fromUrl == fromBody ? fromBody : null;
            var approved = status.Equals("OK", StringComparison.OrdinalIgnoreCase);
            var confirmation = Text(root, "Confirmation");
            // בביט ובהעברה בקליק אין מספר אישור של חברת אשראי; בכרטיס ובארנקים, OK בלי אישור = עסקה זמנית.
            var method = Text(root, "PaymentMethod");
            var temporary = approved && confirmation is null
                            && method is not ("Bit" or "DigitalTransfer");
            var raw = Recorded
                .Where(name => Text(root, name) is not null)
                .ToDictionary(name => name, name => Text(root, name));
            return new PaymentNotification(
                Text(root, "ID"),
                created,
                approved,
                Number(root, "Amount"),
                (int?)(Number(root, "Tashloumim") ?? Number(root, "Tashlumim")),
                Text(root, "Param2"),
                confirmation,
                JsonSerializer.Serialize(raw),
                Temporary: temporary);
        }
    }

    /// <summary>הסיבה לניסיון שנכשל, ללוג: קוד חברת האשראי או הוראה לחלון (NEED CAPTCHA וכו'), בלי פרטי לקוח.</summary>
    public static string? FailureCode(ReadOnlySpan<byte> body)
    {
        try
        {
            using var json = JsonDocument.Parse(body.ToArray());
            return json.RootElement.ValueKind == JsonValueKind.Object
                ? Text(json.RootElement, "BackMessage") ?? Text(json.RootElement, "ErrorCode")
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>ערך שדה כטקסט (מחרוזת או מספר), בלי רווחים מסביב; null כשאין או ריק.</summary>
    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString()!.Trim(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    /// <summary>ערך שדה כמספר, גם כשהגיע כמחרוזת ("1,234.50"); null כשאינו מספר.</summary>
    private static decimal? Number(JsonElement element, string name) =>
        Text(element, name) is { } text
        && decimal.TryParse(text.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
}
