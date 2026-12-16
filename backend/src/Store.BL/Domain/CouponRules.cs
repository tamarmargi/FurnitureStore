using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Domain;

/// <summary>
/// כללי הקופונים (F32, D41): מתי קופון תקף, על אילו שורות הוא חל, וכמה הנחה הוא נותן. בלי גישה למסד, לבדיקות יחידה.
/// </summary>
public static class CouponRules
{
    public const string Inactive = "CouponInactive";
    public const string NotStarted = "CouponNotStarted";
    public const string Expired = "CouponExpired";
    public const string Exhausted = "CouponExhausted";
    public const string MinOrderNotMet = "CouponMinOrderNotMet";
    public const string NotApplicable = "CouponNotApplicable";

    /// <summary>הודעה ללקוח לכל סיבה שהקופון לא חל.</summary>
    public static string Message(string issue, CouponRow coupon) => issue switch
    {
        NotStarted => "הקופון עוד לא בתוקף.",
        Expired => "תוקף הקופון הסתיים.",
        Exhausted => "הקופון כבר נוצל עד הסוף.",
        MinOrderNotMet => $"הקופון חל מסכום הזמנה של {coupon.MinOrderAmount:#,0.##} ₪. אפשר להוסיף מוצרים או להסיר את הקופון.",
        NotApplicable => "הקופון לא חל על המוצרים שבסל (מוצרים במבצע, או מקטגוריה אחרת). אפשר להסיר אותו.",
        _ => "הקופון אינו פעיל.",
    };

    /// <summary>קוד להשוואה: בלי רווחים מסביב, באותיות גדולות.</summary>
    public static string NormalizeCode(string? code) => (code ?? "").Trim().ToUpperInvariant();

    /// <summary>
    /// האם אפשר להשתמש בקופון עכשיו, בלי קשר לסל: פעיל, בטווח התאריכים, ולא נוצל עד המכסה. מחזיר את הסיבה, או null.
    /// </summary>
    public static string? Availability(CouponRow coupon, DateTime nowUtc) =>
        !coupon.IsActive ? Inactive
        : coupon.ValidFrom is { } from && nowUtc < from ? NotStarted
        : coupon.ValidTo is { } to && nowUtc >= to ? Expired
        : coupon.UsageLimit is { } limit && coupon.UsedCount >= limit ? Exhausted
        : null;

    /// <summary>הסכום שנשאר תמיד לתשלום על המוצרים שהקופון חל עליהם: נדרים פלוס לא מחייבת 0 (D41).</summary>
    public const decimal MinRemaining = 1m;

    /// <summary>
    /// ההנחה על הסכום שהקופון חל עליו: אחוז (עד 90%, מעוגל לאגורה) או סכום קבוע, ותמיד נשאר לפחות 1 ש"ח מהסכום הזה.
    /// ההובלה לא בכלל.
    /// </summary>
    public static decimal Discount(CouponRow coupon, decimal eligibleAmount)
    {
        var discount = coupon.Type == CouponType.Percent
            ? Math.Round(eligibleAmount * coupon.Value / 100m, 2, MidpointRounding.AwayFromZero)
            : coupon.Value;
        return Math.Max(0, Math.Min(discount, eligibleAmount - MinRemaining));
    }

    /// <summary>
    /// טווח התוקף ב-UTC מימים בשעון ישראל (כמו בבאנרים, D35): מתחילת היום הראשון עד סוף היום האחרון (כולל).
    /// </summary>
    public static (DateTime? From, DateTime? To) ToUtcRange(DateOnly? from, DateOnly? to) => (
        from is { } f ? IsraelTime.StartOfDayUtc(f) : null,
        to is { } t ? IsraelTime.StartOfDayUtc(t.AddDays(1)) : null);

    /// <summary>הימים בשעון ישראל מטווח ה-UTC השמור (ההפך של ToUtcRange).</summary>
    public static (DateOnly? From, DateOnly? To) ToIsraelDays(DateTime? from, DateTime? to) => (
        from is { } f ? DateOnly.FromDateTime(IsraelTime.FromUtc(f)) : null,
        to is { } t ? DateOnly.FromDateTime(IsraelTime.FromUtc(t)).AddDays(-1) : null);
}
