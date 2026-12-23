using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Content;
using Store.BL.Mapping;
using Store.BL.Results;
using Store.BL.Services.ChangeLog;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Content;

/// <summary>עריכת תוכן האתר בממשק הניהול (F28): פרטי החנות, הפס העליון, באנרים ועמודי תוכן.</summary>
public interface IContentCommandService
{
    /// <summary>שומר את פרטי החנות. 409 כשמישהו שמר לפני כן. קלט לא תקין זורק ValidationException.</summary>
    Task<ContentSaveResult<StoreDetailsDto>> UpdateStoreDetailsAsync(UpdateStoreDetailsRequest request, string actor,
        CancellationToken ct);

    /// <summary>שומר את כל הודעות הפס העליון. 409 כשמישהו שמר לפני כן.</summary>
    Task<ContentSaveResult<TopBarDto>> UpdateTopBarAsync(UpdateTopBarRequest request, string actor, CancellationToken ct);

    /// <summary>יוצר באנר. RowVersion לא נשלח ביצירה.</summary>
    Task<AdminBannerDto> CreateBannerAsync(SaveBannerRequest request, CancellationToken ct);

    /// <summary>מעדכן באנר. 404, או 409 עם המצב העדכני.</summary>
    Task<ContentSaveResult<AdminBannerDto>> UpdateBannerAsync(int id, SaveBannerRequest request, CancellationToken ct);

    /// <summary>מוחק באנר. 404, או 409 כשהבאנר השתנה מאז שנטען.</summary>
    Task<ContentSaveResult<AdminBannerDto>> DeleteBannerAsync(int id, string? rowVersion, CancellationToken ct);

    /// <summary>שומר עמוד תוכן, אחרי סינון ה-HTML. 404 ל-Slug שאינו אחד מחמשת העמודים, או 409.</summary>
    Task<ContentSaveResult<AdminContentPageDto>> UpdatePageAsync(string slug, UpdateContentPageRequest request,
        string actor, CancellationToken ct);
}

/// <summary>מימוש עם RowVersion. ה-Cache של התוכן מתנקה רק אחרי שמירה מוצלחת.</summary>
public sealed class ContentCommandService(
    IContentRepository content,
    IContentCache cache,
    ICatalogCache catalogCache,
    IValidator<UpdateStoreDetailsRequest> detailsValidator,
    IValidator<UpdateTopBarRequest> topBarValidator,
    IValidator<SaveBannerRequest> bannerValidator,
    IValidator<UpdateContentPageRequest> pageValidator,
    IChangeRecorder changeRecorder,
    ILogger<ContentCommandService> logger) : IContentCommandService
{
    /// <summary>שדות ריקים נשמרים ריקים; רווחים מסביב נמחקים; תמונות ריקות או כפולות מסוננות.</summary>
    public async Task<ContentSaveResult<StoreDetailsDto>> UpdateStoreDetailsAsync(UpdateStoreDetailsRequest request,
        string actor, CancellationToken ct)
    {
        await detailsValidator.EnsureValidAsync(request, ct);

        var value = new StoreDetailsValue(
            request.Address?.Trim() ?? "",
            request.Phone?.Trim() ?? "",
            NormalizeLines(request.OpeningHours),
            (request.ShowroomImages ?? []).Select(u => u.Trim()).Distinct(StringComparer.Ordinal).ToList(),
            request.Email?.Trim() ?? "");

        return await SaveSettingAsync(SiteSettingValues.StoreDetailsKey, SiteSettingValues.Serialize(value),
            request.RowVersion, actor, ContentMapping.ToStoreDetails, ChangeLogTypes.StoreDetails, "פרטי החנות",
            DescribeStoreDetails, ct);
    }

    /// <summary>ההודעות נשמרות לפי הסדר שנשלח, בלי רווחים מסביב; קישור ריק נשמר כ-null.</summary>
    public async Task<ContentSaveResult<TopBarDto>> UpdateTopBarAsync(UpdateTopBarRequest request, string actor,
        CancellationToken ct)
    {
        await topBarValidator.EnsureValidAsync(request, ct);

        var value = new TopBarValue(request.Messages!
            .Select(m => new TopBarMessageValue(m.Text.Trim(), string.IsNullOrWhiteSpace(m.LinkUrl) ? null : m.LinkUrl.Trim(),
                m.IsActive))
            .ToList());

        return await SaveSettingAsync(SiteSettingValues.TopBarKey, SiteSettingValues.Serialize(value),
            request.RowVersion, actor, ContentMapping.ToTopBar, ChangeLogTypes.TopBar, "פס עליון", DescribeTopBar, ct);
    }

    /// <summary>שומר ומנקה את ה-Cache, כדי שהבאנר יופיע מיד (אם הוא בתוך התאריכים).</summary>
    public async Task<AdminBannerDto> CreateBannerAsync(SaveBannerRequest request, CancellationToken ct)
    {
        await bannerValidator.EnsureValidAsync(request, ct);

        var banner = new Banner();
        Apply(banner, request);
        content.AddBanner(banner);
        if (!await content.TrySaveChangesAsync(ct))
        {
            throw new InvalidOperationException("A new banner cannot conflict with another update.");
        }

        cache.Invalidate();
        logger.LogInformation("Banner {BannerId} created", banner.Id);
        var created = ContentMapping.ToAdminBanner(banner, DateTime.UtcNow);
        // The id is known only after saving: the log entry follows in its own save.
        changeRecorder.Record(ChangeLogTypes.Banner, banner.Id, BannerName(created), ChangeLogActions.Created,
            FieldChanges.Between(null, DescribeBanner(created)));
        await changeRecorder.SaveAsync(ct);
        return created;
    }

    /// <summary>RowVersion חובה בעדכון; RowVersion ישן מחזיר את הבאנר העדכני.</summary>
    public async Task<ContentSaveResult<AdminBannerDto>> UpdateBannerAsync(int id, SaveBannerRequest request,
        CancellationToken ct)
    {
        await bannerValidator.EnsureValidAsync(request, ct);
        var rowVersion = RequireRowVersion(request.RowVersion);

        var banner = await content.FindBannerForUpdateAsync(id, ct);
        if (banner is null)
        {
            return new ContentSaveResult<AdminBannerDto>.NotFound();
        }

        if (!banner.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return new ContentSaveResult<AdminBannerDto>.Conflict(ContentMapping.ToAdminBanner(banner, DateTime.UtcNow));
        }

        var before = ContentMapping.ToAdminBanner(banner, DateTime.UtcNow);
        Apply(banner, request);
        var after = ContentMapping.ToAdminBanner(banner, DateTime.UtcNow);
        changeRecorder.Record(ChangeLogTypes.Banner, id, BannerName(after), ChangeLogActions.Updated,
            FieldChanges.Between(DescribeBanner(before), DescribeBanner(after)));
        if (!await content.TrySaveChangesAsync(ct))
        {
            return await BannerConflictAsync(id, ct);
        }

        cache.Invalidate();
        return new ContentSaveResult<AdminBannerDto>.Success(ContentMapping.ToAdminBanner(banner, DateTime.UtcNow));
    }

    /// <summary>RowVersion חובה, כדי לא למחוק באנר שמנהלת אחרת שינתה הרגע.</summary>
    public async Task<ContentSaveResult<AdminBannerDto>> DeleteBannerAsync(int id, string? rowVersion, CancellationToken ct)
    {
        var expected = RequireRowVersion(rowVersion);

        var banner = await content.FindBannerForUpdateAsync(id, ct);
        if (banner is null)
        {
            return new ContentSaveResult<AdminBannerDto>.NotFound();
        }

        var deleted = ContentMapping.ToAdminBanner(banner, DateTime.UtcNow);
        if (!banner.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new ContentSaveResult<AdminBannerDto>.Conflict(deleted);
        }

        changeRecorder.Record(ChangeLogTypes.Banner, id, BannerName(deleted), ChangeLogActions.Deleted,
            FieldChanges.Between(DescribeBanner(deleted), null));
        content.RemoveBanner(banner);
        if (!await content.TrySaveChangesAsync(ct))
        {
            return await BannerConflictAsync(id, ct);
        }

        cache.Invalidate();
        logger.LogInformation("Banner {BannerId} deleted", id);
        return new ContentSaveResult<AdminBannerDto>.Success(deleted);
    }

    /// <summary>
    /// ה-HTML מסונן לפני השמירה (D35), כך שגם בקשה שעוקפת את העורך לא מכניסה קוד לאתר. עמוד שנשאר ריק לא יוצג באתר,
    /// ומפת האתר מתעדכנת (Cache הקטלוג מתנקה).
    /// </summary>
    public async Task<ContentSaveResult<AdminContentPageDto>> UpdatePageAsync(string slug, UpdateContentPageRequest request,
        string actor, CancellationToken ct)
    {
        await pageValidator.EnsureValidAsync(request, ct);
        var rowVersion = RowVersions.Decode(request.RowVersion)!;

        var page = await content.FindPageForUpdateAsync(slug.Trim().ToLowerInvariant(), ct);
        if (page is null)
        {
            return new ContentSaveResult<AdminContentPageDto>.NotFound();
        }

        if (!page.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return new ContentSaveResult<AdminContentPageDto>.Conflict(ContentMapping.ToAdminPage(page));
        }

        var before = DescribePage(page);
        var oldHtml = page.Html;
        page.Title = request.Title!.Trim();
        page.Html = ContentRules.SanitizeHtml(request.Html);
        page.SeoTitle = string.IsNullOrWhiteSpace(request.SeoTitle) ? null : request.SeoTitle.Trim();
        page.SeoDescription = string.IsNullOrWhiteSpace(request.SeoDescription) ? null : request.SeoDescription.Trim();
        page.UpdatedBy = actor;
        var pageChanges = FieldChanges.Between(before, DescribePage(page)).ToList();
        if (page.Html != oldHtml)
        {
            // The text itself is too long for the log: only that it changed (and whether it is empty now).
            pageChanges.Add(new Dtos.Products.ProductChangeDto("התוכן", oldHtml.Length == 0 ? "ריק" : "הגרסה הקודמת",
                page.Html.Length == 0 ? "ריק" : "גרסה חדשה"));
        }

        changeRecorder.Record(ChangeLogTypes.ContentPage, page.Id, page.Title, ChangeLogActions.Updated, pageChanges);

        if (!await content.TrySaveChangesAsync(ct))
        {
            var current = await content.GetPageAsync(page.Slug, ct);
            return current is null
                ? new ContentSaveResult<AdminContentPageDto>.NotFound()
                : new ContentSaveResult<AdminContentPageDto>.Conflict(ContentMapping.ToAdminPage(current));
        }

        cache.Invalidate();
        // A page that became empty or got its first text leaves or joins the sitemap (T-50), kept in the catalog cache.
        catalogCache.Invalidate();
        return new ContentSaveResult<AdminContentPageDto>.Success(ContentMapping.ToAdminPage(page));
    }

    /// <summary>
    /// שמירה של הגדרה אחת: בלי RowVersion = שמירה ראשונה (409 אם כבר נשמרה); עם RowVersion = עדכון (409 אם השתנתה).
    /// </summary>
    private async Task<ContentSaveResult<T>> SaveSettingAsync<T>(string key, string json, string? rowVersion, string actor,
        Func<SiteSettingRow?, T> map, string logType, string logName,
        Func<T, IReadOnlyList<(string Label, string? Value)>> describe, CancellationToken ct)
    {
        var setting = await content.FindSettingForUpdateAsync(key, ct);
        var expected = rowVersion is null ? null : RowVersions.Decode(rowVersion);

        if (setting is null)
        {
            if (expected is not null)
            {
                // ה-RowVersion שייך להגדרה שנמחקה מהמסד: מחזירים את המצב העדכני (ריק).
                return new ContentSaveResult<T>.Conflict(map(null));
            }

            setting = new SiteSetting { Key = key };
            content.AddSetting(setting);
        }
        else if (expected is null || !setting.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new ContentSaveResult<T>.Conflict(map(ToRow(setting)));
        }

        var before = describe(map(setting.Value.Length == 0 ? null : ToRow(setting)));
        setting.Value = json;
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedBy = actor;
        changeRecorder.Record(logType, 0, logName, ChangeLogActions.Updated, FieldChanges.Between(before, describe(map(ToRow(setting)))));

        if (!await content.TrySaveChangesAsync(ct))
        {
            var current = (await content.GetSettingsAsync([key], ct)).FirstOrDefault();
            return new ContentSaveResult<T>.Conflict(map(current));
        }

        cache.Invalidate();
        return new ContentSaveResult<T>.Success(map(ToRow(setting)));
    }

    /// <summary>פרטי החנות כפי שהיומן מציג אותם (D70); תמונות האולם לפי שם הקובץ, בסדר שלהן.</summary>
    private static IReadOnlyList<(string Label, string? Value)> DescribeStoreDetails(StoreDetailsDto d) =>
    [
        ("כתובת", d.Address),
        ("טלפון", d.Phone),
        ("מייל", d.Email),
        ("שעות פתיחה", d.OpeningHours.Replace('\n', ' ')),
        ("תמונות האולם", string.Join(", ", d.ShowroomImages.Select(u => u[(u.LastIndexOf('/') + 1)..]))),
    ];

    /// <summary>הפס העליון כפי שהיומן מציג אותו: שורה לכל הודעה לפי מקומה, עם הקישור ואם היא מוסתרת.</summary>
    private static IReadOnlyList<(string Label, string? Value)> DescribeTopBar(TopBarDto bar) =>
        bar.Messages.Select((m, i) => ($"הודעה {i + 1}",
            (string?)$"{m.Text}{(m.LinkUrl is null ? "" : $" → {m.LinkUrl}")}{(m.IsActive ? "" : " (מוסתרת)")}")).ToList();

    /// <summary>באנר כפי שהיומן מציג אותו.</summary>
    private static IReadOnlyList<(string Label, string? Value)> DescribeBanner(AdminBannerDto b) =>
    [
        ("כותרת", b.Title),
        ("טקסט", b.Text),
        ("טקסט הכפתור", b.ButtonText),
        ("קישור", b.LinkUrl),
        ("תמונה למחשב", b.DesktopImageUrl),
        ("תמונה למובייל", b.MobileImageUrl),
        ("מתאריך", FieldChanges.Date(b.StartsOn)),
        ("עד תאריך", FieldChanges.Date(b.EndsOn)),
        ("מקום בסדר", b.SortOrder.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("פעיל", FieldChanges.YesNo(b.IsActive)),
    ];

    /// <summary>השם של באנר ביומן: הכותרת, או "באנר ללא כותרת".</summary>
    private static string BannerName(AdminBannerDto b) => string.IsNullOrWhiteSpace(b.Title) ? "באנר ללא כותרת" : b.Title;

    /// <summary>עמוד תוכן כפי שהיומן מציג אותו (התוכן עצמו נבדק בנפרד).</summary>
    private static IReadOnlyList<(string Label, string? Value)> DescribePage(ContentPage page) =>
    [
        ("כותרת", page.Title),
        ("כותרת לגוגל", page.SeoTitle),
        ("תיאור לגוגל", page.SeoDescription),
    ];

    /// <summary>מעתיק את שדות הבקשה לבאנר. התאריכים לפי שעון ישראל: מתחילת יום ההתחלה ועד סוף יום הסיום.</summary>
    private static void Apply(Banner banner, SaveBannerRequest request)
    {
        banner.Title = Trimmed(request.Title);
        banner.Text = Trimmed(request.Text);
        banner.ButtonText = Trimmed(request.ButtonText);
        banner.LinkUrl = Trimmed(request.LinkUrl);
        banner.DesktopImageUrl = request.DesktopImageUrl!.Trim();
        banner.MobileImageUrl = request.MobileImageUrl!.Trim();
        banner.StartsAt = request.StartsOn is { } start ? IsraelTime.StartOfDayUtc(start) : null;
        banner.EndsAt = request.EndsOn is { } end ? IsraelTime.StartOfDayUtc(end.AddDays(1)) : null;
        banner.SortOrder = request.SortOrder;
        banner.IsActive = request.IsActive;
    }

    /// <summary>409 עם הבאנר העדכני, או 404 אם נמחק בינתיים.</summary>
    private async Task<ContentSaveResult<AdminBannerDto>> BannerConflictAsync(int id, CancellationToken ct)
    {
        var current = await content.GetBannerAsync(id, ct);
        return current is null
            ? new ContentSaveResult<AdminBannerDto>.NotFound()
            : new ContentSaveResult<AdminBannerDto>.Conflict(ContentMapping.ToAdminBanner(current, DateTime.UtcNow));
    }

    /// <summary>RowVersion תקין, או ValidationException (400).</summary>
    private static byte[] RequireRowVersion(string? rowVersion) =>
        RowVersions.Decode(rowVersion) ??
        throw new Exceptions.ValidationException("RowVersion", "חסר RowVersion תקין. יש לטעון מחדש.");

    /// <summary>שורות בלי רווחים מסביב ובלי שורות ריקות בהתחלה ובסוף; ירידות שורה אחידות (\n).</summary>
    private static string NormalizeLines(string? text) =>
        string.Join('\n', (text ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.Trim())).Trim('\n');

    /// <summary>טקסט בלי רווחים מסביב, או null כשהוא ריק.</summary>
    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>שורה לקריאה מההגדרה שבמעקב, אחרי השמירה (עם ה-RowVersion החדש).</summary>
    private static SiteSettingRow ToRow(SiteSetting s) => new(s.Key, s.Value, s.UpdatedAt, s.UpdatedBy, s.RowVersion);
}
