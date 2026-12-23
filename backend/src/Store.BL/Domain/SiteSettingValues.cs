using System.Text.Encodings.Web;
using System.Text.Json;

namespace Store.BL.Domain;

/// <summary>פרטי החנות כפי שנשמרים ב-SiteSettings תחת המפתח "store.details".</summary>
public sealed record StoreDetailsValue(string Address, string Phone, string OpeningHours, IReadOnlyList<string> ShowroomImages,
    string? Email = null)
{
    public static readonly StoreDetailsValue Empty = new("", "", "", []);
}

/// <summary>הודעה בפס העליון כפי שנשמרת ב-SiteSettings.</summary>
public sealed record TopBarMessageValue(string Text, string? LinkUrl, bool IsActive);

/// <summary>הפס העליון כפי שנשמר ב-SiteSettings תחת המפתח "site.topBar".</summary>
public sealed record TopBarValue(IReadOnlyList<TopBarMessageValue> Messages)
{
    public static readonly TopBarValue Empty = new([]);
}

/// <summary>המפתחות של הגדרות האתר והמרת הערכים מ-JSON ואליו.</summary>
public static class SiteSettingValues
{
    public const string StoreDetailsKey = "store.details";
    public const string TopBarKey = "site.topBar";

    // עברית נשמרת כמו שהיא (לא \uXXXX), כדי שאפשר יהיה לקרוא את הערך במסד.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>JSON לשמירה במסד.</summary>
    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Json);

    /// <summary>
    /// הערך מה-JSON, או fallback כשאין שורה או שה-JSON פגום (למשל נערך ידנית במסד), כדי שהאתר לא ייפול בגלל הגדרה.
    /// </summary>
    public static T Deserialize<T>(string? json, T fallback) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return fallback;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, Json) ?? fallback;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }
}
