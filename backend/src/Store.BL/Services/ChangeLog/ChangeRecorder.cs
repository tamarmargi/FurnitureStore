using System.Globalization;
using Microsoft.Extensions.Logging;
using Store.BL.Domain;
using Store.BL.Dtos.Products;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.ChangeLog;

/// <summary>The kinds of item the admin change log records (R7, D70). Products are written by their own services.</summary>
public static class ChangeLogTypes
{
    public const string Product = ProductHistory.EntityType;
    public const string Category = "Category";
    public const string CategoryAttributes = "CategoryAttributes";
    public const string Attribute = "Attribute";
    public const string Coupon = "Coupon";
    public const string StoreDetails = "StoreDetails";
    public const string TopBar = "TopBar";
    public const string Banner = "Banner";
    public const string ContentPage = "ContentPage";
    public const string AdminUser = "AdminUser";

    public static readonly IReadOnlyList<string> All =
        [Product, Category, CategoryAttributes, Attribute, Coupon, StoreDetails, TopBar, Banner, ContentPage, AdminUser];
}

/// <summary>The actions written to the change log (besides the products' own).</summary>
public static class ChangeLogActions
{
    public const string Created = "Created";
    public const string Updated = "Updated";
    public const string Deleted = "Deleted";
    public const string Reordered = "Reordered";
    public const string Invited = "Invited";
    public const string InviteResent = "InviteResent";
    public const string Removed = "Removed";
    public const string Unlocked = "Unlocked";
}

/// <summary>
/// The admin who is signed in, for "who changed it" (R7). Implemented in the API from the request's user; empty outside
/// a request.
/// </summary>
public interface IAdminActor
{
    /// <summary>שם המשתמש של המנהלת המחוברת (נשמר במסד בלבד, לא בלוג).</summary>
    string Name { get; }
}

/// <summary>
/// Writes an entry to the admin change log (R7, D70): what changed, field by field ("before" and "after" by their
/// Hebrew label), on which item (its name at the time), by whom and when. The entry joins the same save as the change
/// itself; for a new item, whose id is known only after saving, it is written right after (SaveAsync).
/// </summary>
public interface IChangeRecorder
{
    /// <summary>מוסיף רשומה ליומן (נשמרת עם השמירה הבאה). שינוי בלי שדות ששונו (עריכה שלא שינתה כלום) לא נרשם.</summary>
    void Record(string entityType, int entityId, string? entityName, string action, IReadOnlyList<ProductChangeDto> changes);

    /// <summary>שומר רשומות שנוספו אחרי שהשינוי כבר נשמר.</summary>
    Task SaveAsync(CancellationToken ct);
}

/// <summary>מימוש מעל המאגר של היומן.</summary>
public sealed class ChangeRecorder(IAdminChangeLogRepository changeLog, IAdminActor actor, ILogger<ChangeRecorder> logger)
    : IChangeRecorder
{
    /// <summary>עדכון או שינוי סדר שלא שינו כלום לא נרשמים; יצירה, מחיקה ושאר הפעולות תמיד.</summary>
    public void Record(string entityType, int entityId, string? entityName, string action, IReadOnlyList<ProductChangeDto> changes)
    {
        if (action is ChangeLogActions.Updated or ChangeLogActions.Reordered && changes.Count == 0)
        {
            return;
        }

        changeLog.Add(new AdminChangeLog
        {
            EntityType = entityType,
            EntityId = entityId,
            EntityName = entityName is { Length: > 200 } ? entityName[..200] : entityName,
            Action = action,
            DiffJson = ProductHistory.Serialize(changes, snapshot: null),
            ChangedBy = string.IsNullOrWhiteSpace(actor.Name) ? "unknown" : actor.Name,
            ChangedAt = DateTime.UtcNow,
        });
    }

    /// <summary>
    /// SaveChanges של המאגר (אותו DbContext). השינוי עצמו כבר נשמר, ולכן כישלון כאן לא מכשיל את הבקשה (לחיצה חוזרת הייתה
    /// יוצרת פריט כפול): רק נרשם בלוג, עם המזהים בלבד.
    /// </summary>
    public async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await changeLog.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "A change log entry could not be saved after its change");
        }
    }
}

/// <summary>
/// Builds the field-by-field changes: each item is described as label → value (Hebrew labels, values as shown), and
/// the changes are the labels whose value differs. Long texts are shortened; a rich text is only marked as changed.
/// </summary>
public static class FieldChanges
{
    public const int MaxValueLength = 300;

    /// <summary>השדות שהשתנו בין שני תיאורים (null = הפריט לא היה, או נמחק).</summary>
    public static IReadOnlyList<ProductChangeDto> Between(IReadOnlyList<(string Label, string? Value)>? before,
        IReadOnlyList<(string Label, string? Value)>? after)
    {
        // A repeated label (two attributes with the same name) keeps its first value, never throws.
        var old = (before ?? []).GroupBy(f => f.Label).ToDictionary(g => g.Key, g => Clean(g.First().Value));
        var now = (after ?? []).GroupBy(f => f.Label).ToDictionary(g => g.Key, g => Clean(g.First().Value));
        var labels = (after ?? before ?? []).Select(f => f.Label)
            .Concat((before ?? []).Select(f => f.Label)).Distinct();
        return labels
            .Select(label => new ProductChangeDto(label, old.GetValueOrDefault(label), now.GetValueOrDefault(label)))
            .Where(c => c.Before != c.After)
            .ToList();
    }

    /// <summary>כן/לא לתצוגה.</summary>
    public static string YesNo(bool value) => value ? "כן" : "לא";

    /// <summary>מספר לתצוגה, בלי אפסים מיותרים.</summary>
    public static string? Number(decimal? value) => value?.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>תאריך לתצוגה (dd.MM.yyyy).</summary>
    public static string? Date(DateOnly? value) => value?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>ריק = null, וטקסט ארוך מקוצר.</summary>
    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var text = value.Trim();
        return text.Length > MaxValueLength ? text[..MaxValueLength] + "…" : text;
    }
}
