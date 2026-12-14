namespace Store.BL.Domain;

/// <summary>המרה משעון UTC (כך נשמרים כל התאריכים) לשעון ישראל, לתצוגה בלבד, למשל במיילים.</summary>
public static class IsraelTime
{
    // שם IANA (Linux, ו-Windows עם ICU) או שם Windows. אם אף אחד לא קיים בשרת (קונטיינר בלי tzdata, T-71),
    // נשאר UTC: תאריך במייל לא שווה כישלון של תשלום.
    private static readonly TimeZoneInfo Zone =
        Find("Asia/Jerusalem") ?? Find("Israel Standard Time") ?? TimeZoneInfo.Utc;

    /// <summary>התאריך והשעה בישראל, כולל שעון קיץ.</summary>
    public static DateTime FromUtc(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>אזור הזמן לפי השם, או null אם אינו קיים במערכת.</summary>
    private static TimeZoneInfo? Find(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null;
}
