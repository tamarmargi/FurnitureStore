using Store.BL.Domain;
using Store.BL.Dtos.Content;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Mapping;

/// <summary>המרה מהגדרות, באנרים ועמודי תוכן ל-DTOs של האתר ושל ממשק הניהול.</summary>
public static class ContentMapping
{
    /// <summary>פרטי החנות מההגדרה (או ריקים כשעוד לא נשמרו).</summary>
    public static StoreDetailsDto ToStoreDetails(SiteSettingRow? row)
    {
        var value = SiteSettingValues.Deserialize(row?.Value, StoreDetailsValue.Empty);
        return new StoreDetailsDto(
            value.Address ?? "",
            value.Phone ?? "",
            value.OpeningHours ?? "",
            value.ShowroomImages ?? [],
            row?.UpdatedAt,
            row?.UpdatedBy,
            row is null ? null : RowVersions.Encode(row.RowVersion),
            value.Email ?? "");
    }

    /// <summary>הפס העליון מההגדרה (או ריק כשעוד לא נשמר).</summary>
    public static TopBarDto ToTopBar(SiteSettingRow? row)
    {
        var value = SiteSettingValues.Deserialize(row?.Value, TopBarValue.Empty);
        return new TopBarDto(
            (value.Messages ?? []).Select(m => new AdminTopBarMessageDto(m.Text, m.LinkUrl, m.IsActive)).ToList(),
            row?.UpdatedAt,
            row?.UpdatedBy,
            row is null ? null : RowVersions.Encode(row.RowVersion));
    }

    /// <summary>באנר לאתר.</summary>
    public static BannerDto ToBanner(Banner b) =>
        new(b.Id, b.Title, b.Text, b.ButtonText, b.LinkUrl, b.DesktopImageUrl, b.MobileImageUrl);

    /// <summary>באנר לניהול: תאריכי ההצגה לפי שעון ישראל (הסיום כולל), ו-IsLive לפי nowUtc.</summary>
    public static AdminBannerDto ToAdminBanner(Banner b, DateTime nowUtc) => new(
        b.Id,
        b.Title,
        b.Text,
        b.ButtonText,
        b.LinkUrl,
        b.DesktopImageUrl,
        b.MobileImageUrl,
        b.StartsAt is { } start ? DateOnly.FromDateTime(IsraelTime.FromUtc(start)) : null,
        b.EndsAt is { } end ? DateOnly.FromDateTime(IsraelTime.FromUtc(end)).AddDays(-1) : null,
        b.SortOrder,
        b.IsActive,
        IsLive(b, nowUtc),
        b.UpdatedAt,
        RowVersions.Encode(b.RowVersion));

    /// <summary>באנר מוצג: פעיל, ההתחלה כבר הגיעה והסיום עוד לא.</summary>
    public static bool IsLive(Banner b, DateTime nowUtc) =>
        b.IsActive && (b.StartsAt is null || b.StartsAt <= nowUtc) && (b.EndsAt is null || b.EndsAt > nowUtc);

    /// <summary>עמוד תוכן לאתר.</summary>
    public static ContentPageDto ToPage(ContentPage p) =>
        new(p.Slug, p.Title, p.Html, p.SeoTitle, p.SeoDescription, p.UpdatedAt);

    /// <summary>עמוד תוכן לעריכה.</summary>
    public static AdminContentPageDto ToAdminPage(ContentPage p) => new(
        p.Slug, p.Title, p.Html, p.SeoTitle, p.SeoDescription, p.UpdatedAt, p.UpdatedBy, RowVersions.Encode(p.RowVersion));
}
