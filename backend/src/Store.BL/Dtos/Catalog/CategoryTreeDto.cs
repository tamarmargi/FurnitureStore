namespace Store.BL.Dtos.Catalog;

/// <summary>
/// קטגוריה בעץ התפריט (F01). Path הוא שרשרת ה-Slugs מהשורש, למשל "bedroom/separate-beds", כי Slug ייחודי רק בתוך אותו אב.
/// FromPrice = "החל מ-X ₪": המחיר הנמוך בקטגוריה ובכל תתי-הקטגוריות שלה, או null אם אין מוצר עם מחיר.
/// BannerUrl ו-TopText = הבאנר והטקסט העליון בראש עמוד הקטגוריה (T-21), null כשהמנהלת לא מילאה.
/// SeoTitle ו-SeoDescription = הכותרת והתיאור למנועי חיפוש (T-50), null כשהמנהלת לא מילאה.
/// </summary>
public sealed record CategoryTreeDto(
    int Id,
    string Name,
    string Slug,
    string Path,
    string? ImageUrl,
    bool ShowInMenu,
    decimal? FromPrice,
    IReadOnlyList<CategoryTreeDto> Children,
    string? BannerUrl = null,
    string? TopText = null,
    string? SeoTitle = null,
    string? SeoDescription = null);
