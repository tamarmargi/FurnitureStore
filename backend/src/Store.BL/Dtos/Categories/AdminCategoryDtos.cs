namespace Store.BL.Dtos.Categories;

/// <summary>
/// צומת בעץ הקטגוריות של ממשק הניהול, כולל קטגוריות מוסתרות. Path = הכתובת באתר (slug/slug). Level = 1 לקטגוריה
/// ראשית, עד 3. ProductCount = מוצרים שמשויכים ישירות לקטגוריה (בלי תתי-הקטגוריות).
/// </summary>
public sealed record AdminCategoryNodeDto(
    int Id,
    int? ParentId,
    string Name,
    string Slug,
    string Path,
    int Level,
    string? ImageUrl,
    bool IsVisible,
    bool ShowInMenu,
    int SortOrder,
    int ProductCount,
    string RowVersion,
    IReadOnlyList<AdminCategoryNodeDto> Children);

/// <summary>קטגוריה לעריכה, עם כל השדות.</summary>
public sealed record AdminCategoryDto(
    int Id,
    int? ParentId,
    string Name,
    string Slug,
    string Path,
    string? ImageUrl,
    string? BannerUrl,
    string? TopText,
    bool IsVisible,
    bool ShowInMenu,
    int SortOrder,
    string? SeoTitle,
    string? SeoDescription,
    DateTime UpdatedAt,
    string RowVersion);

/// <summary>
/// יצירה או עדכון של קטגוריה. ParentId = null לקטגוריה ראשית; שינוי ParentId מעביר את הקטגוריה עם כל תתי-הקטגוריות
/// שלה. Slug = אותיות לועזיות קטנות, ספרות ומקפים, עד 100 תווים. SortOrder = null: ביצירה בסוף הרשימה, בעדכון בלי
/// שינוי. RowVersion חובה בעדכון ולא נשלח ביצירה.
/// </summary>
public sealed record SaveCategoryRequest(
    int? ParentId,
    string? Name,
    string? Slug,
    string? ImageUrl,
    string? BannerUrl,
    string? TopText,
    bool IsVisible,
    bool ShowInMenu,
    int? SortOrder,
    string? SeoTitle,
    string? SeoDescription,
    string? RowVersion);

/// <summary>
/// סדר חדש לקטגוריות תחת אותו אב (גרירה בממשק). Ids = כל תתי-הקטגוריות של האב, בסדר הרצוי. ParentId = null
/// לקטגוריות הראשיות.
/// </summary>
public sealed record ReorderCategoriesRequest(int? ParentId, IReadOnlyList<int>? Ids);
