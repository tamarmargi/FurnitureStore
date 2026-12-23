using Microsoft.Extensions.Options;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Content;
using Store.BL.Mapping;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Content;

/// <summary>קריאת תוכן האתר (F28): לאתר (מה-Cache) ולממשק הניהול (תמיד מהמסד).</summary>
public interface IContentQueryService
{
    /// <summary>שם החנות, פרטי החנות וההודעות הפעילות בפס העליון. מה-Cache של שעה.</summary>
    Task<SiteInfoDto> GetSiteInfoAsync(CancellationToken ct);

    /// <summary>הבאנרים שמוצגים עכשיו, לפי הסדר.</summary>
    Task<IReadOnlyList<BannerDto>> GetBannersAsync(CancellationToken ct);

    /// <summary>עמוד תוכן לאתר, או null כשאין כזה או שעוד לא נכתב בו תוכן.</summary>
    Task<ContentPageDto?> GetPageAsync(string slug, CancellationToken ct);

    /// <summary>פרטי החנות לעריכה.</summary>
    Task<StoreDetailsDto> GetStoreDetailsAsync(CancellationToken ct);

    /// <summary>הפס העליון לעריכה, כולל הודעות כבויות.</summary>
    Task<TopBarDto> GetTopBarAsync(CancellationToken ct);

    /// <summary>כל הבאנרים לניהול, כולל כבויים ומתוזמנים.</summary>
    Task<IReadOnlyList<AdminBannerDto>> ListBannersAsync(CancellationToken ct);

    /// <summary>באנר לעריכה, או null.</summary>
    Task<AdminBannerDto?> GetBannerAsync(int id, CancellationToken ct);

    /// <summary>רשימת עמודי התוכן לניהול.</summary>
    Task<IReadOnlyList<AdminContentPageSummaryDto>> ListPagesAsync(CancellationToken ct);

    /// <summary>עמוד תוכן לעריכה, או null.</summary>
    Task<AdminContentPageDto?> GetAdminPageAsync(string slug, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository וה-Cache.</summary>
public sealed class ContentQueryService(
    IContentRepository content,
    IContentCache cache,
    IOptions<StoreOptions> storeOptions) : IContentQueryService
{
    private static readonly string[] SiteKeys = [SiteSettingValues.StoreDetailsKey, SiteSettingValues.TopBarKey];

    /// <summary>שתי ההגדרות בשאילתה אחת, ונשמרות יחד ב-Cache.</summary>
    public async Task<SiteInfoDto> GetSiteInfoAsync(CancellationToken ct) =>
        (await cache.GetAsync("site", async token =>
        {
            var rows = await content.GetSettingsAsync(SiteKeys, token);
            var details = ContentMapping.ToStoreDetails(rows.FirstOrDefault(r => r.Key == SiteSettingValues.StoreDetailsKey));
            var topBar = ContentMapping.ToTopBar(rows.FirstOrDefault(r => r.Key == SiteSettingValues.TopBarKey));
            var pages = (await content.ListPagesAsync(token))
                .Where(p => ContentRules.IsPublishedPage(p.Slug, p.IsEmpty))
                .Select(p => new ContentPageLinkDto(p.Slug, p.Title))
                .ToList();
            return new SiteInfoDto(
                storeOptions.Value.Name,
                details.Address,
                details.Phone,
                details.OpeningHours,
                details.ShowroomImages,
                topBar.Messages.Where(m => m.IsActive).Select(m => new TopBarMessageDto(m.Text, m.LinkUrl)).ToList(),
                pages,
                details.Email);
        }, ct))!;

    /// <summary>
    /// ב-Cache נשמרים הבאנרים הפעילים שעוד לא הסתיימו; תאריכי ההתחלה והסיום נבדקים בכל בקשה, כדי שבאנר יופיע וייעלם
    /// בזמן גם בתוך השעה של ה-Cache.
    /// </summary>
    public async Task<IReadOnlyList<BannerDto>> GetBannersAsync(CancellationToken ct)
    {
        var active = await cache.GetAsync<IReadOnlyList<CachedBanner>>("banners", async token =>
            (await content.ListActiveBannersAsync(DateTime.UtcNow, token))
                .Select(b => new CachedBanner(ContentMapping.ToBanner(b), b.StartsAt, b.EndsAt))
                .ToList(), ct);
        var now = DateTime.UtcNow;
        return active!
            .Where(b => (b.StartsAt is null || b.StartsAt <= now) && (b.EndsAt is null || b.EndsAt > now))
            .Select(b => b.Banner)
            .ToList();
    }

    /// <summary>באנר ב-Cache: ה-DTO (שאינו משתנה) ותאריכי ההצגה, כדי לסנן לפי הזמן בכל בקשה.</summary>
    private sealed record CachedBanner(BannerDto Banner, DateTime? StartsAt, DateTime? EndsAt);

    /// <summary>עמוד ב-Cache; Page = null לעמוד שעוד ריק, כדי שגם הוא לא ייקרא מהמסד בכל בקשה.</summary>
    private sealed record CachedPage(ContentPageDto? Page);

    /// <summary>
    /// Slug באותיות קטנות; Slug שאינו אחד מחמשת העמודים מחזיר null בלי לגשת למסד. עמוד ריק לא מוצג (404), כדי שלא
    /// יופיע עמוד תקנון ריק, וגם התשובה "ריק" נשמרת ב-Cache עד השמירה הבאה.
    /// </summary>
    public async Task<ContentPageDto?> GetPageAsync(string slug, CancellationToken ct)
    {
        var normalized = slug.Trim().ToLowerInvariant();
        if (!ContentPageSlugs.IsKnown(normalized))
        {
            return null;
        }

        var cached = await cache.GetAsync($"page:{normalized}", async token =>
        {
            var entity = await content.GetPageAsync(normalized, token);
            return new CachedPage(entity is null || entity.Html.Length == 0 ? null : ContentMapping.ToPage(entity));
        }, ct);
        return cached!.Page;
    }

    /// <summary>מהמסד, בלי Cache, כדי שהעריכה תתחיל מה-RowVersion העדכני.</summary>
    public async Task<StoreDetailsDto> GetStoreDetailsAsync(CancellationToken ct) =>
        ContentMapping.ToStoreDetails((await content.GetSettingsAsync([SiteSettingValues.StoreDetailsKey], ct)).FirstOrDefault());

    /// <summary>מהמסד, בלי Cache.</summary>
    public async Task<TopBarDto> GetTopBarAsync(CancellationToken ct) =>
        ContentMapping.ToTopBar((await content.GetSettingsAsync([SiteSettingValues.TopBarKey], ct)).FirstOrDefault());

    /// <summary>מהמסד, לפי סדר ההצגה.</summary>
    public async Task<IReadOnlyList<AdminBannerDto>> ListBannersAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return (await content.ListBannersAsync(ct)).Select(b => ContentMapping.ToAdminBanner(b, now)).ToList();
    }

    /// <summary>מהמסד.</summary>
    public async Task<AdminBannerDto?> GetBannerAsync(int id, CancellationToken ct)
    {
        var banner = await content.GetBannerAsync(id, ct);
        return banner is null ? null : ContentMapping.ToAdminBanner(banner, DateTime.UtcNow);
    }

    /// <summary>מהמסד, בלי התוכן עצמו.</summary>
    public async Task<IReadOnlyList<AdminContentPageSummaryDto>> ListPagesAsync(CancellationToken ct) =>
        (await content.ListPagesAsync(ct))
            .Select(p => new AdminContentPageSummaryDto(p.Slug, p.Title, p.IsEmpty, p.UpdatedAt, p.UpdatedBy))
            .ToList();

    /// <summary>מהמסד.</summary>
    public async Task<AdminContentPageDto?> GetAdminPageAsync(string slug, CancellationToken ct)
    {
        var page = await content.GetPageAsync(slug.Trim().ToLowerInvariant(), ct);
        return page is null ? null : ContentMapping.ToAdminPage(page);
    }
}
