using System.Text.Json;

namespace Store.BL.Domain;

/// <summary>קריאה של הבחירות שנשמרו בשורת הזמנה (OptionsSnapshot), לתצוגה במייל ובעמוד ההזמנה.</summary>
public static class OrderSnapshot
{
    /// <summary>
    /// "צבע: אפור, ידיות: זהב, פינוי רהיט ישן" מתוך ה-JSON שנשמר בשורת ההזמנה. Snapshot במבנה לא צפוי מחזיר טקסט
    /// ריק, כי תצוגה חלקית עדיפה על תשלום או עמוד שנכשלים.
    /// </summary>
    public static string Describe(string snapshotJson)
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
}
