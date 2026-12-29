namespace Store.BL.Domain;

/// <summary>
/// המרה בין שעון UTC (כך נשמרים כל התאריכים) לשעון ישראל: לתצוגה, למשל במיילים, ולסינון לפי תאריך בניהול.
/// </summary>
public static class IsraelTime
{
    // שם IANA (Linux, ו-Windows עם ICU) או שם Windows. אם אף אחד לא קיים בשרת (קונטיינר בלי tzdata, T-71),
    // נשאר UTC: תאריך במייל לא שווה כישלון של תשלום.
    private static readonly TimeZoneInfo Zone =
        Find("Asia/Jerusalem") ?? Find("Israel Standard Time") ?? TimeZoneInfo.Utc;

    /// <summary>התאריך והשעה בישראל, כולל שעון קיץ.</summary>
    public static DateTime FromUtc(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>התאריך של היום בישראל.</summary>
    public static DateOnly Today() => DateOnly.FromDateTime(FromUtc(DateTime.UtcNow));

    /// <summary>תחילת היום (חצות) בישראל, ב-UTC. לסינון לפי תאריכים שהמנהלת בוחרת.</summary>
    public static DateTime StartOfDayUtc(DateOnly date) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), Zone);

    /// <summary>
    /// זמן בשעון ישראל (כפי שמערכת חיצונית כותבת אותו) ב-UTC. שעה שלא קיימת במעבר לשעון קיץ נחשבת שעה אחר כך.
    /// </summary>
    public static DateTime ToUtc(DateTime israelTime)
    {
        var local = DateTime.SpecifyKind(israelTime, DateTimeKind.Unspecified);
        return Zone.IsInvalidTime(local)
            ? TimeZoneInfo.ConvertTimeToUtc(local.AddHours(1), Zone)
            : TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }

    /// <summary>אזור הזמן לפי השם, או null אם אינו קיים במערכת.</summary>
    private static TimeZoneInfo? Find(string id) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) ? zone : null;
}
