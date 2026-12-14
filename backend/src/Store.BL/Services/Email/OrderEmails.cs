using System.Globalization;
using System.Text.Json;
using Store.BL.Domain;
using Store.DAL.Entities;

namespace Store.BL.Services.Email;

/// <summary>
/// הנתונים של מיילי ההזמנה (docs/email-templates.md): אישור ללקוח והתראה לחנות. הנתונים נשמרים בתור כטקסט פשוט,
/// והתבנית מקודדת אותם ל-HTML בשליחה. החשבונית (F38) והפרטים של החנות (F28) יתווספו ב-T-36 וב-T-46.
/// </summary>
public static class OrderEmails
{
    private static readonly CultureInfo Hebrew = CultureInfo.GetCultureInfo("he-IL");

    /// <summary>מייל האישור ללקוח, אחרי שהתשלום אושר. leadTime = טווח ימי העבודה, או null כשאינו ידוע.</summary>
    public static Dictionary<string, string> Confirmation(Order order, string? leadTime) => new()
    {
        ["firstName"] = order.FirstName,
        ["orderNumber"] = order.OrderNumber.ToString(CultureInfo.InvariantCulture),
        ["orderDate"] = IsraelTime.FromUtc(order.PaidAt ?? order.CreatedAt).ToString("dd/MM/yyyy", Hebrew),
        ["items"] = ItemLines(order, withSku: false),
        ["subtotal"] = Money(order.Subtotal),
        ["deliveryFee"] = Money(order.DeliveryFee),
        ["total"] = Money(order.Total),
        ["installments"] = order.Installments.ToString(CultureInfo.InvariantCulture),
        ["address"] = Address(order),
        ["notes"] = order.DeliveryNotes ?? "",
        ["leadTime"] = leadTime ?? "",
    };

    /// <summary>ההתראה לחנות על הזמנה חדשה ששולמה, עם קישור להזמנה בממשק הניהול.</summary>
    public static Dictionary<string, string> StoreNotification(Order order, string? approvalNumber, string publicBaseUrl) => new()
    {
        ["orderNumber"] = order.OrderNumber.ToString(CultureInfo.InvariantCulture),
        ["orderDateTime"] = IsraelTime.FromUtc(order.PaidAt ?? order.CreatedAt).ToString("dd/MM/yyyy HH:mm", Hebrew),
        ["fullName"] = $"{order.FirstName} {order.LastName}",
        ["phone"] = order.Phone,
        ["email"] = order.Email,
        ["address"] = Address(order),
        ["notes"] = order.DeliveryNotes ?? "אין",
        ["items"] = ItemLines(order, withSku: true),
        ["total"] = Money(order.Total),
        ["installments"] = order.Installments.ToString(CultureInfo.InvariantCulture),
        ["approvalNumber"] = approvalNumber ?? "",
        ["adminUrl"] = $"{publicBaseUrl.TrimEnd('/')}/admin/orders/{order.OrderNumber}",
    };

    /// <summary>שורה לכל פריט: שם, הבחירות מה-Snapshot, כמות וסכום. לחנות גם המק"ט.</summary>
    private static string ItemLines(Order order, bool withSku) => string.Join('\n', order.Items
        .OrderBy(i => i.Id)
        .Select(i =>
        {
            var name = withSku ? $"{i.NameSnapshot} ({i.SkuSnapshot})" : i.NameSnapshot;
            var options = Options(i.OptionsSnapshot);
            var parts = new[] { name, options, $"כמות {i.Quantity}", $"{Money(i.LineTotal)} ₪" };
            return string.Join(" · ", parts.Where(p => p.Length > 0));
        }));

    /// <summary>
    /// "צבע: אפור, ידיות: זהב, פינוי רהיט ישן" מתוך ה-JSON שנשמר בשורת ההזמנה. Snapshot במבנה לא צפוי מחזיר טקסט
    /// ריק, כי מייל לא מושלם עדיף על תשלום שנכשל.
    /// </summary>
    private static string Options(string snapshotJson)
    {
        try
        {
            using var json = JsonDocument.Parse(snapshotJson);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return "";
            }

            var choices = Items(root, "choices").Select(x => $"{Text(x, "name")}: {Text(x, "value")}");
            var addons = Items(root, "addons").Select(x => Text(x, "name"));
            return string.Join(", ", choices.Concat(addons).Where(s => s.Trim(':', ' ').Length > 0));
        }
        catch (JsonException)
        {
            return "";
        }

        static IEnumerable<JsonElement> Items(JsonElement root, string name) =>
            root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).ToList()
                : [];

        static string Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    /// <summary>הכתובת בשורה אחת: רחוב, עיר, קומה ומעלית.</summary>
    private static string Address(Order order)
    {
        var floor = order.Floor is null ? "" : $" · קומה {order.Floor}";
        return $"{order.Street}, {order.City}{floor} · {(order.HasElevator ? "יש מעלית" : "אין מעלית")}";
    }

    /// <summary>סכום בשקלים עם מפריד אלפים, בלי אגורות כשהן אפס.</summary>
    private static string Money(decimal amount) => amount.ToString("#,0.##", CultureInfo.InvariantCulture);
}
