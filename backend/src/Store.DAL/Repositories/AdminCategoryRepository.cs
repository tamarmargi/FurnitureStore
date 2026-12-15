using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>קטגוריה בעץ של ממשק הניהול, כולל מוסתרות. ProductCount = מוצרים שמשויכים ישירות לקטגוריה.</summary>
public sealed record AdminCategoryRow(
    int Id,
    int? ParentId,
    string Name,
    string Slug,
    string? ImageUrl,
    bool IsVisible,
    bool ShowInMenu,
    int SortOrder,
    int ProductCount,
    DateTime UpdatedAt,
    byte[] RowVersion);

/// <summary>גישה לקטגוריות בממשק הניהול (F27): העץ, עריכה, העברה ומחיקה עם העברת המוצרים.</summary>
public interface IAdminCategoryRepository
{
    /// <summary>כל הקטגוריות, כולל מוסתרות, עם מספר המוצרים הישירים. העץ קטן (עשרות עד מאות שורות).</summary>
    Task<IReadOnlyList<AdminCategoryRow>> ListAsync(CancellationToken ct);

    /// <summary>קטגוריה אחת לקריאה בלבד, או null.</summary>
    Task<Category?> GetAsync(int id, CancellationToken ct);

    /// <summary>כל הקטגוריות במעקב, לעריכה: מזיזים ובודקים עומק ו-Slug על העץ כולו.</summary>
    Task<IReadOnlyList<Category>> LoadAllForUpdateAsync(CancellationToken ct);

    /// <summary>כמה מוצרים וקופונים קשורים לקטגוריה (מוצר = משויך אליה, או שהיא הקטגוריה הראשית שלו).</summary>
    Task<(int Products, int Coupons)> CountReferencesAsync(int categoryId, CancellationToken ct);

    /// <summary>מוסיף קטגוריה.</summary>
    void Add(Category category);

    /// <summary>
    /// מעביר את המוצרים והקופונים מקטגוריה אחת לאחרת (D36): מוצר שכבר נמצא ביעד רק מאבד את השיוך הישן, והקטגוריה הראשית
    /// שלו מתעדכנת. רץ במסד, בלי לטעון את המוצרים. צריך לרוץ בתוך טרנזקציה יחד עם המחיקה.
    /// </summary>
    Task MoveReferencesAsync(int fromId, int toId, CancellationToken ct);

    /// <summary>מוחק קטגוריה (שיוכי המאפיינים שלה נמחקים איתה).</summary>
    void Remove(Category category);

    /// <summary>
    /// רושם הפניות 301 מהכתובות הישנות לחדשות: הפניה קיימת לכתובת ישנה עוברת לכתובת החדשה (בלי שרשרת), והפניה מכתובת
    /// שעכשיו שוב בשימוש נמחקת (בלי לולאה).
    /// </summary>
    Task AddRedirectsAsync(IReadOnlyDictionary<string, string> oldToNew, DateTime nowUtc, CancellationToken ct);

    /// <summary>מוחק הפניות מהכתובת הזו, כי היא שוב כתובת של קטגוריה קיימת.</summary>
    Task RemoveRedirectsFromAsync(string path, CancellationToken ct);

    /// <summary>false כשקטגוריה השתנתה במקביל (RowVersion) או ש-Slug נתפס באותו רגע; אז השינויים נזרקים.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>שוכח את כל מה שנטען, לפני ניסיון חוזר.</summary>
    void ClearTracking();
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminCategoryRepository(AppDbContext db) : IAdminCategoryRepository
{
    /// <summary>Projection עם ספירה מהאינדקס של ProductCategories (CategoryId ראשון).</summary>
    public async Task<IReadOnlyList<AdminCategoryRow>> ListAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking()
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Id)
            .Select(c => new AdminCategoryRow(c.Id, c.ParentId, c.Name, c.Slug, c.ImageUrl, c.IsVisible, c.ShowInMenu,
                c.SortOrder, c.ProductCategories.Count(), c.UpdatedAt, c.RowVersion))
            .ToListAsync(ct);

    /// <summary>לפי המפתח הראשי.</summary>
    public Task<Category?> GetAsync(int id, CancellationToken ct) =>
        db.Categories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    /// <summary>כל העץ במעקב.</summary>
    public async Task<IReadOnlyList<Category>> LoadAllForUpdateAsync(CancellationToken ct) =>
        await db.Categories.ToListAsync(ct);

    /// <summary>שתי ספירות: מוצרים (שיוך או קטגוריה ראשית) וקופונים.</summary>
    public async Task<(int Products, int Coupons)> CountReferencesAsync(int categoryId, CancellationToken ct)
    {
        var products = await db.Products
            .CountAsync(p => p.PrimaryCategoryId == categoryId || p.Categories.Any(c => c.CategoryId == categoryId), ct);
        var coupons = await db.Coupons.CountAsync(c => c.CategoryId == categoryId, ct);
        return (products, coupons);
    }

    /// <summary>מוסיף ל-ChangeTracker.</summary>
    public void Add(Category category) => db.Categories.Add(category);

    /// <summary>
    /// בלי SQL גולמי, כדי להישאר נייד בין מסדים: המזהים של המוצרים שעוד לא ביעד נטענים (מספרים בלבד), והשיוכים החדשים
    /// נשמרים ב-SaveChanges של אותה טרנזקציה; השיוכים הישנים, הקטגוריה הראשית והקופונים מתעדכנים במסד.
    /// </summary>
    public async Task MoveReferencesAsync(int fromId, int toId, CancellationToken ct)
    {
        var productIds = await db.ProductCategories
            .Where(pc => pc.CategoryId == fromId
                         && !db.ProductCategories.Any(t => t.CategoryId == toId && t.ProductId == pc.ProductId))
            .Select(pc => pc.ProductId)
            .ToListAsync(ct);
        db.ProductCategories.AddRange(productIds.Select(id => new ProductCategory { CategoryId = toId, ProductId = id }));
        await db.ProductCategories.Where(pc => pc.CategoryId == fromId).ExecuteDeleteAsync(ct);
        await db.Products.Where(p => p.PrimaryCategoryId == fromId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.PrimaryCategoryId, toId), ct);
        await db.Coupons.Where(c => c.CategoryId == fromId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CategoryId, toId), ct);
    }

    /// <summary>מסמן למחיקה.</summary>
    public void Remove(Category category) => db.Categories.Remove(category);

    /// <summary>שלוש פעולות במסד לכל זוג, ואז הוספה. הכתובות באותיות קטנות (D25).</summary>
    public async Task AddRedirectsAsync(IReadOnlyDictionary<string, string> oldToNew, DateTime nowUtc, CancellationToken ct)
    {
        foreach (var (oldPath, newPath) in oldToNew)
        {
            await db.UrlRedirects.Where(r => r.NewPath == oldPath)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.NewPath, newPath), ct);
            await db.UrlRedirects.Where(r => r.OldPath == newPath || r.OldPath == oldPath).ExecuteDeleteAsync(ct);
            db.UrlRedirects.Add(new UrlRedirect { OldPath = oldPath, NewPath = newPath, CreatedAt = nowUtc });
        }

        // הפניה שהפכה להפניה לעצמה (שינוי וחזרה) מיותרת.
        await db.UrlRedirects.Where(r => r.OldPath == r.NewPath).ExecuteDeleteAsync(ct);
    }

    /// <summary>לפי האינדקס הייחודי על OldPath.</summary>
    public Task RemoveRedirectsFromAsync(string path, CancellationToken ct) =>
        db.UrlRedirects.Where(r => r.OldPath == path).ExecuteDeleteAsync(ct);

    /// <summary>
    /// התנגשות RowVersion, או Slug שקטגוריה אחרת תפסה באותו רגע (נבדק בשאילתה, בלי להסתמך על מספרי שגיאה של
    /// SQL Server): false, וה-ChangeTracker מתנקה. כל שגיאה אחרת נזרקת הלאה.
    /// </summary>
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
        catch (DbUpdateException)
        {
            var pending = db.ChangeTracker.Entries<Category>()
                .Where(e => e.State is EntityState.Added or EntityState.Modified)
                .Select(e => (e.Entity.Id, e.Entity.ParentId, e.Entity.Slug))
                .ToList();
            db.ChangeTracker.Clear();
            foreach (var (id, parentId, slug) in pending)
            {
                if (await db.Categories.AnyAsync(c => c.ParentId == parentId && c.Slug == slug && c.Id != id, ct))
                {
                    return false;
                }
            }

            throw;
        }
    }

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();
}
