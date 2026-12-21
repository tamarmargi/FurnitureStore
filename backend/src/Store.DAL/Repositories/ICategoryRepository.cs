namespace Store.DAL.Repositories;

/// <summary>קטגוריה מוצגת באתר, בשורה שטוחה. ה-BL בונה ממנה את העץ.</summary>
public sealed record CategoryRow(int Id, int? ParentId, string Name, string Slug, string? ImageUrl, int SortOrder, bool ShowInMenu,
    string? BannerUrl = null, string? TopText = null, string? SeoTitle = null, string? SeoDescription = null);

/// <summary>המחיר האפקטיבי הנמוך בקטגוריה אחת, רק ממוצרים שמשויכים אליה ישירות.</summary>
public sealed record CategoryMinPrice(int CategoryId, decimal MinPrice);

/// <summary>שליפות על קטגוריות.</summary>
public interface ICategoryRepository
{
    /// <summary>כל הקטגוריות המוצגות באתר (IsVisible), כולל תתי-קטגוריות, בלי Tracking.</summary>
    Task<IReadOnlyList<CategoryRow>> GetVisibleAsync(CancellationToken ct);

    /// <summary>
    /// המחיר הנמוך לכל קטגוריה מתוך המוצרים שמשויכים אליה ישירות, מוצגים, לרכישה ועם מחיר.
    /// הצבירה אל קטגוריות האב נעשית ב-BL, כי עץ של כמה עשרות קטגוריות לא מצדיק שאילתה רקורסיבית.
    /// </summary>
    Task<IReadOnlyList<CategoryMinPrice>> GetDirectMinPricesAsync(CancellationToken ct);
}
