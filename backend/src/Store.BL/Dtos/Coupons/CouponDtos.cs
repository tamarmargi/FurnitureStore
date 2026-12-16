using Store.BL.Dtos.Common;

namespace Store.BL.Dtos.Coupons;

/// <summary>פרמטרי רשימת הקופונים בניהול: <c>?q=SUMMER&amp;state=active&amp;page=1</c>.</summary>
public sealed class AdminCouponQueryParameters : PagedQuery
{
    public const int MaxPageSize = 100;

    /// <summary>תחילת הקוד.</summary>
    public string? Q { get; set; }

    /// <summary>active = אפשר להשתמש בו עכשיו; inactive = מושבת, לא בתוקף או נוצל. בלי ערך: הכול.</summary>
    public string? State { get; set; }
}

/// <summary>
/// קופון בניהול (F32, D41). Type = Percent או FixedAmount. ValidFrom/ValidTo = ימים בשעון ישראל, היום האחרון כולל.
/// State = Active, Inactive, Scheduled (עוד לא התחיל), Expired או Exhausted (נוצל עד המכסה). UsedCount = הזמנות
/// שנוצרו עם הקופון ולא בוטלו לפני תשלום; OrderCount = כל ההזמנות שהשתמשו בו (אז אי אפשר למחוק, רק להשבית).
/// </summary>
public sealed record AdminCouponDto(
    int Id,
    string Code,
    string Type,
    decimal Value,
    decimal? MinOrderAmount,
    int? CategoryId,
    string? CategoryName,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    int? UsageLimit,
    int UsedCount,
    bool IsActive,
    string State,
    int OrderCount,
    DateTime UpdatedAt,
    string RowVersion);

/// <summary>
/// יצירה או עדכון של קופון. Code = אותיות באנגלית, ספרות ומקפים (נשמר באותיות גדולות). Value = אחוז (1-100) או סכום
/// בש"ח. CategoryId = רק מוצרים מהקטגוריה ותתי-הקטגוריות שלה; null = כל החנות. RowVersion חובה בעדכון.
/// </summary>
public sealed record SaveCouponRequest(
    string? Code,
    string? Type,
    decimal? Value,
    decimal? MinOrderAmount,
    int? CategoryId,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    int? UsageLimit,
    bool? IsActive,
    string? RowVersion);
