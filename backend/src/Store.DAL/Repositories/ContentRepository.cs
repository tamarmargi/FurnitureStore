using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>הגדרה לקריאה בלבד: הערך (JSON) וה-RowVersion.</summary>
public sealed record SiteSettingRow(string Key, string Value, DateTime UpdatedAt, string? UpdatedBy, byte[] RowVersion);

/// <summary>סיכום עמוד תוכן לרשימה בניהול. IsEmpty = עוד לא נכתב בו תוכן.</summary>
public sealed record ContentPageSummaryRow(string Slug, string Title, bool IsEmpty, DateTime UpdatedAt, string? UpdatedBy);

/// <summary>גישה לתוכן האתר (F28): הגדרות, באנרים ועמודי תוכן.</summary>
public interface IContentRepository
{
    /// <summary>ההגדרות לפי המפתחות, לקריאה בלבד. מפתח שאין לו שורה לא מופיע.</summary>
    Task<IReadOnlyList<SiteSettingRow>> GetSettingsAsync(IReadOnlyCollection<string> keys, CancellationToken ct);

    /// <summary>הגדרה אחת לעדכון, או null אם עוד לא נשמרה.</summary>
    Task<SiteSetting?> FindSettingForUpdateAsync(string key, CancellationToken ct);

    /// <summary>מוסיף הגדרה חדשה (נשמרת ב-TrySaveChangesAsync).</summary>
    void AddSetting(SiteSetting setting);

    /// <summary>כל הבאנרים לממשק הניהול, לפי סדר ההצגה.</summary>
    Task<IReadOnlyList<Banner>> ListBannersAsync(CancellationToken ct);

    /// <summary>
    /// הבאנרים הפעילים שעוד לא הסתיימו (EndsAt ריק או אחרי nowUtc), לפי סדר ההצגה. תאריך ההתחלה נבדק בזמן הבקשה, כדי
    /// שבאנר מתוזמן יופיע בזמן גם כשהרשימה ב-Cache.
    /// </summary>
    Task<IReadOnlyList<Banner>> ListActiveBannersAsync(DateTime nowUtc, CancellationToken ct);

    /// <summary>באנר לקריאה בלבד, או null.</summary>
    Task<Banner?> GetBannerAsync(int id, CancellationToken ct);

    /// <summary>באנר לעדכון או למחיקה, או null.</summary>
    Task<Banner?> FindBannerForUpdateAsync(int id, CancellationToken ct);

    /// <summary>מוסיף באנר.</summary>
    void AddBanner(Banner banner);

    /// <summary>מוחק באנר.</summary>
    void RemoveBanner(Banner banner);

    /// <summary>רשימת עמודי התוכן לניהול, בלי התוכן עצמו.</summary>
    Task<IReadOnlyList<ContentPageSummaryRow>> ListPagesAsync(CancellationToken ct);

    /// <summary>עמוד תוכן לפי Slug לקריאה בלבד, או null.</summary>
    Task<ContentPage?> GetPageAsync(string slug, CancellationToken ct);

    /// <summary>עמוד תוכן לעדכון, או null.</summary>
    Task<ContentPage?> FindPageForUpdateAsync(string slug, CancellationToken ct);

    /// <summary>
    /// שומר. false כשהשורה השתנתה במקביל (RowVersion), או כששתי מנהלות יצרו את אותה הגדרה בבת אחת; אז השינויים נזרקים.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class ContentRepository(AppDbContext db) : IContentRepository
{
    /// <summary>לפי המפתח הראשי.</summary>
    public async Task<IReadOnlyList<SiteSettingRow>> GetSettingsAsync(IReadOnlyCollection<string> keys, CancellationToken ct) =>
        await db.SiteSettings.AsNoTracking()
            .Where(s => keys.Contains(s.Key))
            .Select(s => new SiteSettingRow(s.Key, s.Value, s.UpdatedAt, s.UpdatedBy, s.RowVersion))
            .ToListAsync(ct);

    /// <summary>לפי המפתח הראשי, במעקב.</summary>
    public Task<SiteSetting?> FindSettingForUpdateAsync(string key, CancellationToken ct) =>
        db.SiteSettings.FirstOrDefaultAsync(s => s.Key == key, ct);

    /// <summary>מוסיף ל-ChangeTracker.</summary>
    public void AddSetting(SiteSetting setting) => db.SiteSettings.Add(setting);

    /// <summary>לפי SortOrder ואז Id, כדי שהסדר יהיה יציב.</summary>
    public async Task<IReadOnlyList<Banner>> ListBannersAsync(CancellationToken ct) =>
        await db.Banners.AsNoTracking().OrderBy(b => b.SortOrder).ThenBy(b => b.Id).ToListAsync(ct);

    /// <summary>לפי האינדקס (IsActive, SortOrder).</summary>
    public async Task<IReadOnlyList<Banner>> ListActiveBannersAsync(DateTime nowUtc, CancellationToken ct) =>
        await db.Banners.AsNoTracking()
            .Where(b => b.IsActive && (b.EndsAt == null || b.EndsAt > nowUtc))
            .OrderBy(b => b.SortOrder).ThenBy(b => b.Id)
            .ToListAsync(ct);

    /// <summary>לפי המפתח הראשי.</summary>
    public Task<Banner?> GetBannerAsync(int id, CancellationToken ct) =>
        db.Banners.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);

    /// <summary>לפי המפתח הראשי, במעקב.</summary>
    public Task<Banner?> FindBannerForUpdateAsync(int id, CancellationToken ct) =>
        db.Banners.FirstOrDefaultAsync(b => b.Id == id, ct);

    /// <summary>מוסיף ל-ChangeTracker.</summary>
    public void AddBanner(Banner banner) => db.Banners.Add(banner);

    /// <summary>מסמן למחיקה.</summary>
    public void RemoveBanner(Banner banner) => db.Banners.Remove(banner);

    /// <summary>Projection בלי עמודת ה-HTML.</summary>
    public async Task<IReadOnlyList<ContentPageSummaryRow>> ListPagesAsync(CancellationToken ct) =>
        await db.ContentPages.AsNoTracking()
            .OrderBy(p => p.Id)
            .Select(p => new ContentPageSummaryRow(p.Slug, p.Title, p.Html == "", p.UpdatedAt, p.UpdatedBy))
            .ToListAsync(ct);

    /// <summary>לפי האינדקס הייחודי על Slug.</summary>
    public Task<ContentPage?> GetPageAsync(string slug, CancellationToken ct) =>
        db.ContentPages.AsNoTracking().FirstOrDefaultAsync(p => p.Slug == slug, ct);

    /// <summary>לפי האינדקס הייחודי על Slug, במעקב.</summary>
    public Task<ContentPage?> FindPageForUpdateAsync(string slug, CancellationToken ct) =>
        db.ContentPages.FirstOrDefaultAsync(p => p.Slug == slug, ct);

    /// <summary>התנגשות RowVersion, או הגדרה חדשה שמישהו אחר יצר באותו רגע: false, וה-ChangeTracker מתנקה.</summary>
    public async Task<bool> TrySaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
        catch (DbUpdateException) when (db.ChangeTracker.Entries<SiteSetting>().Any(e => e.State == EntityState.Added))
        {
            // רק אם ההגדרה נוצרה בינתיים על ידי בקשה אחרת זו התנגשות; כל שגיאה אחרת נזרקת הלאה (500 ולוג).
            var keys = db.ChangeTracker.Entries<SiteSetting>()
                .Where(e => e.State == EntityState.Added).Select(e => e.Entity.Key).ToList();
            db.ChangeTracker.Clear();
            if (await db.SiteSettings.AsNoTracking().AnyAsync(s => keys.Contains(s.Key), ct))
            {
                return false;
            }

            throw;
        }
    }
}
