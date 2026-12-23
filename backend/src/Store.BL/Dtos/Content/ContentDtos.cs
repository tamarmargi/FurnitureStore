namespace Store.BL.Dtos.Content;

/// <summary>
/// מה שכל עמוד באתר צריך (F28): שם החנות, פרטי החנות (כולל מייל החנות, D71) ופס ההודעות העליון (רק ההודעות הפעילות). OpeningHours = טקסט
/// חופשי בכמה שורות (D35). שדה שהמנהלת עוד לא מילאה מגיע ריק. Pages = עמודי התוכן שיש בהם תוכן, לפי הסדר — רק אליהם
/// מקשרים באתר (D73).
/// </summary>
public sealed record SiteInfoDto(
    string StoreName,
    string Address,
    string Phone,
    string OpeningHours,
    IReadOnlyList<string> ShowroomImages,
    IReadOnlyList<TopBarMessageDto> TopBar,
    IReadOnlyList<ContentPageLinkDto> Pages,
    string Email = "");

/// <summary>קישור לעמוד תוכן שיש בו תוכן: הכתובת והכותרת שהמנהלת קבעה.</summary>
public sealed record ContentPageLinkDto(string Slug, string Title);

/// <summary>הודעה בפס העליון. LinkUrl = לאן ההודעה מובילה (רשות).</summary>
public sealed record TopBarMessageDto(string Text, string? LinkUrl);

/// <summary>באנר בדף הבית, כפי שהאתר מציג אותו.</summary>
public sealed record BannerDto(
    int Id,
    string? Title,
    string? Text,
    string? ButtonText,
    string? LinkUrl,
    string DesktopImageUrl,
    string MobileImageUrl);

/// <summary>עמוד תוכן לאתר. Html כבר מסונן בשרת (רק תגיות מותרות).</summary>
public sealed record ContentPageDto(
    string Slug,
    string Title,
    string Html,
    string? SeoTitle,
    string? SeoDescription,
    DateTime UpdatedAt);

/// <summary>פרטי החנות בממשק הניהול. RowVersion = null כשעוד לא נשמרו אף פעם.</summary>
public sealed record StoreDetailsDto(
    string Address,
    string Phone,
    string OpeningHours,
    IReadOnlyList<string> ShowroomImages,
    DateTime? UpdatedAt,
    string? UpdatedBy,
    string? RowVersion,
    string Email = "");

/// <summary>
/// שמירת פרטי החנות. RowVersion כפי שהתקבל בקריאה (null בשמירה הראשונה). התמונות = קישורים (העלאה תתווסף ב-T-53).
/// </summary>
public sealed record UpdateStoreDetailsRequest(
    string? Address,
    string? Phone,
    string? OpeningHours,
    IReadOnlyList<string>? ShowroomImages,
    string? RowVersion,
    string? Email = null);

/// <summary>הודעה בפס העליון בממשק הניהול. IsActive = false מסתיר אותה בלי למחוק.</summary>
public sealed record AdminTopBarMessageDto(string Text, string? LinkUrl, bool IsActive);

/// <summary>פס ההודעות העליון בממשק הניהול, לפי סדר ההצגה. RowVersion = null כשעוד לא נשמר.</summary>
public sealed record TopBarDto(
    IReadOnlyList<AdminTopBarMessageDto> Messages,
    DateTime? UpdatedAt,
    string? UpdatedBy,
    string? RowVersion);

/// <summary>שמירת כל ההודעות בפס העליון בבת אחת, לפי הסדר. רשימה ריקה = אין פס.</summary>
public sealed record UpdateTopBarRequest(IReadOnlyList<AdminTopBarMessageDto>? Messages, string? RowVersion);

/// <summary>
/// באנר בממשק הניהול. StartsOn/EndsOn = תאריכי ההצגה לפי שעון ישראל, כולל שני הימים (ריק = בלי הגבלה).
/// IsLive = מוצג באתר עכשיו (פעיל ובתוך התאריכים).
/// </summary>
public sealed record AdminBannerDto(
    int Id,
    string? Title,
    string? Text,
    string? ButtonText,
    string? LinkUrl,
    string DesktopImageUrl,
    string MobileImageUrl,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    int SortOrder,
    bool IsActive,
    bool IsLive,
    DateTime UpdatedAt,
    string RowVersion);

/// <summary>יצירה או עדכון של באנר. RowVersion חובה בעדכון ולא נשלח ביצירה.</summary>
public sealed record SaveBannerRequest(
    string? Title,
    string? Text,
    string? ButtonText,
    string? LinkUrl,
    string? DesktopImageUrl,
    string? MobileImageUrl,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    int SortOrder,
    bool IsActive,
    string? RowVersion);

/// <summary>עמוד תוכן ברשימה בניהול. IsEmpty = עוד לא נכתב בו תוכן (העמוד מוצג באתר רק כשיש בו תוכן).</summary>
public sealed record AdminContentPageSummaryDto(string Slug, string Title, bool IsEmpty, DateTime UpdatedAt, string? UpdatedBy);

/// <summary>עמוד תוכן לעריכה.</summary>
public sealed record AdminContentPageDto(
    string Slug,
    string Title,
    string Html,
    string? SeoTitle,
    string? SeoDescription,
    DateTime UpdatedAt,
    string? UpdatedBy,
    string RowVersion);

/// <summary>שמירת עמוד תוכן. Html מהעורך; השרת מסנן אותו לפני השמירה.</summary>
public sealed record UpdateContentPageRequest(
    string? Title,
    string? Html,
    string? SeoTitle,
    string? SeoDescription,
    string? RowVersion);
