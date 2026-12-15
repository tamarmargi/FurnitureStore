using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace Store.BL.Domain;

/// <summary>הבחירות מעמוד המוצר בפנייה, כ-JSON לעמודה Leads.OptionsSnapshot (עד 2000 תווים).</summary>
public static class LeadSnapshot
{
    public const int MaxLength = 2000;

    // עברית קריאה ב-JSON, במקום \u05XX. תווים כמו " ו-< עדיין מקודדים (6 תווים לתו), ולכן האורך נבדק על התוצאה.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>הבחירות אחרי ניקוי רווחים בקצוות. null כשאין בחירות.</summary>
    public static Dictionary<string, string>? Clean(IReadOnlyDictionary<string, string>? options) =>
        options is { Count: > 0 } ? options.ToDictionary(o => o.Key.Trim(), o => (o.Value ?? "").Trim()) : null;

    /// <summary>ה-JSON שנשמר, או null כשאין בחירות.</summary>
    public static string? Serialize(IReadOnlyDictionary<string, string>? cleaned) =>
        cleaned is null ? null : JsonSerializer.Serialize(cleaned, Json);
}
