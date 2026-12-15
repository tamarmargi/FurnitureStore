using Store.BL.Services.Admin;

namespace Store.Tests.Domain;

/// <summary>גבולות היום והחודש של לוח הבקרה לפי שעון ישראל, כולל ימי מעבר לשעון קיץ וחורף.</summary>
public sealed class DashboardPeriodTests
{
    /// <summary>
    /// 31/12 בשעה 23:30 UTC כבר 1/1 בישראל (חורף, UTC+2): היום והחודש הם של ינואר. 27/3 (יום המעבר לשעון קיץ) ו-25/10
    /// (יום המעבר לשעון חורף): היום מתחיל בחצות בישראל, ו"מחר" מתחיל אחרי 24 שעות לפי השעון הישן או החדש.
    /// </summary>
    [Theory]
    [InlineData("2026-12-31T23:30:00Z", "2027-01-01", "2026-12-31T22:00:00Z", "2027-01-01T22:00:00Z", "2026-12-31T22:00:00Z", "2027-01-31T22:00:00Z")]
    [InlineData("2026-03-27T12:00:00Z", "2026-03-27", "2026-03-26T22:00:00Z", "2026-03-27T21:00:00Z", "2026-02-28T22:00:00Z", "2026-03-31T21:00:00Z")]
    [InlineData("2026-10-25T12:00:00Z", "2026-10-25", "2026-10-24T21:00:00Z", "2026-10-25T22:00:00Z", "2026-09-30T21:00:00Z", "2026-10-31T22:00:00Z")]
    public void PeriodAt_UsesIsraelCalendar(string nowUtc, string today, string todayStart, string tomorrowStart,
        string monthStart, string nextMonthStart)
    {
        var period = DashboardQueryService.PeriodAt(DateTime.Parse(nowUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal));

        Assert.Equal(DateOnly.Parse(today), period.Today);
        Assert.Equal(Utc(todayStart), period.TodayStartUtc);
        Assert.Equal(Utc(tomorrowStart), period.TomorrowStartUtc);
        Assert.Equal(Utc(monthStart), period.MonthStartUtc);
        Assert.Equal(Utc(nextMonthStart), period.NextMonthStartUtc);
    }

    /// <summary>תאריך UTC מטקסט ISO.</summary>
    private static DateTime Utc(string value) =>
        DateTime.Parse(value, null, System.Globalization.DateTimeStyles.AdjustToUniversal);
}
