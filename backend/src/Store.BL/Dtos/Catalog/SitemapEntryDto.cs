namespace Store.BL.Dtos.Catalog;

/// <summary>
/// כתובת אחת במפת האתר (T-50, F36): נתיב באתר שמתחיל ב-"/" (למשל "/product/dream-bed"), ותאריך העדכון האחרון ב-UTC
/// כשהוא ידוע.
/// </summary>
public sealed record SitemapEntryDto(string Path, DateTime? LastModifiedUtc);
