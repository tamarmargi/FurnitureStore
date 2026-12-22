using System.Text.Json;
using Store.BL.Dtos.Products;

namespace Store.BL.Domain;

/// <summary>
/// התוכן של רשומת מוצר ביומן השינויים (R7, D39), בעמודה DiffJson: השדות שהשתנו, ובשמירה מהטופס גם הגרסה המלאה אחרי
/// השמירה (Snapshot), שממנה משחזרים. פעולות Bulk ומחיקה נרשמות בלי גרסה.
/// </summary>
public static class ProductHistory
{
    public const string EntityType = "Product";

    /// <summary>כמה זמן נשמרות הרשומות ביומן.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    private const int MaxValueLength = 200;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>התוכן שנשמר בעמודה.</summary>
    private sealed record Entry(IReadOnlyList<ProductChangeDto> Changes, SaveProductRequest? Snapshot);

    /// <summary>ה-JSON של רשומה: השינויים, והגרסה המלאה (או null).</summary>
    public static string Serialize(IReadOnlyList<ProductChangeDto> changes, SaveProductRequest? snapshot) =>
        JsonSerializer.Serialize(new Entry(changes, snapshot), Json);

    /// <summary>The changes only, without the full version (cheaper to read in a long list).</summary>
    private sealed record ChangesOnly(IReadOnlyList<ProductChangeDto>? Changes);

    /// <summary>
    /// השינויים שברשומה, בלי לבנות את הגרסה המלאה. רשימה ריקה כשאין תוכן או שהוא לא בפורמט הזה.
    /// </summary>
    public static IReadOnlyList<ProductChangeDto> ReadChanges(string? diffJson)
    {
        if (string.IsNullOrWhiteSpace(diffJson))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<ChangesOnly>(diffJson, Json)?.Changes ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>הגרסה המלאה שברשומה, או null.</summary>
    public static SaveProductRequest? ReadSnapshot(string? diffJson) => Read(diffJson)?.Snapshot;

    /// <summary>
    /// השדות שהשתנו בין שתי גרסאות (before = null במוצר חדש: כל השדות שיש להם ערך). בשדה רגיל נרשמים הערך הקודם
    /// והחדש (עד 200 תווים); ברשימה (וריאציות, תמונות...) רק שם השדה.
    /// </summary>
    public static IReadOnlyList<ProductChangeDto> Diff(SaveProductRequest? before, SaveProductRequest after)
    {
        var old = before is null ? (JsonElement?)null : JsonSerializer.SerializeToElement(before, Json);
        var changes = new List<ProductChangeDto>();
        foreach (var property in JsonSerializer.SerializeToElement(after, Json).EnumerateObject())
        {
            if (property.NameEquals("rowVersion"))
            {
                continue;
            }

            JsonElement? previous = old is { } o && o.TryGetProperty(property.Name, out var p) ? p : null;
            if (previous is { } prev && prev.GetRawText() == property.Value.GetRawText()
                || previous is null && IsEmpty(property.Value))
            {
                continue;
            }

            var isList = property.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object
                         || previous?.ValueKind is JsonValueKind.Array or JsonValueKind.Object;
            changes.Add(isList
                ? new ProductChangeDto(property.Name, null, null)
                : new ProductChangeDto(property.Name, Text(previous), Text(property.Value)));
        }

        return changes;
    }

    /// <summary>הערך לתצוגה: טקסט כמו שהוא, מספר או כן/לא כטקסט, null לריק. עד 200 תווים.</summary>
    private static string? Text(JsonElement? value)
    {
        if (value is not { } v || v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        var text = v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.GetRawText();
        return text.Length > MaxValueLength ? text[..MaxValueLength] + "…" : text;
    }

    /// <summary>null, מחרוזת ריקה או רשימה ריקה.</summary>
    private static bool IsEmpty(JsonElement value) =>
        value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
        || value.ValueKind == JsonValueKind.String && value.GetString() is "" or null
        || value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0;

    /// <summary>פענוח התוכן, או null כשאין תוכן או שהוא לא בפורמט הזה.</summary>
    private static Entry? Read(string? diffJson)
    {
        if (string.IsNullOrWhiteSpace(diffJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<Entry>(diffJson, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
