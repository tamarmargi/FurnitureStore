using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>
/// קופון כפי שהסל וההזמנה צריכים אותו (F32, D41): ההגדרות, והשימוש עד עכשיו. Validity ב-UTC: ValidFrom = תחילת היום
/// הראשון, ValidTo = סוף היום האחרון (תחילת היום שאחריו).
/// </summary>
public sealed record CouponRow(
    int Id,
    string Code,
    CouponType Type,
    decimal Value,
    decimal? MinOrderAmount,
    int? CategoryId,
    DateTime? ValidFrom,
    DateTime? ValidTo,
    int? UsageLimit,
    int UsedCount,
    bool IsActive);

/// <summary>שורה ברשימת הקופונים בניהול, עם מספר ההזמנות שהשתמשו בקופון.</summary>
public sealed record AdminCouponListRow(
    int Id,
    string Code,
    CouponType Type,
    decimal Value,
    decimal? MinOrderAmount,
    int? CategoryId,
    string? CategoryName,
    DateTime? ValidFrom,
    DateTime? ValidTo,
    int? UsageLimit,
    int UsedCount,
    bool IsActive,
    int OrderCount,
    DateTime UpdatedAt,
    byte[] RowVersion);

/// <summary>סינון רשימת הקופונים: חיפוש לפי תחילת הקוד (מנורמל), ומצב: הכול, פעילים עכשיו, או לא פעילים/פגי תוקף.</summary>
public sealed record AdminCouponFilter(string? CodePrefix, bool? ActiveNow, DateTime NowUtc, int Skip, int Take);

/// <summary>גישה לקופונים: ניהול (רשימה, עריכה, מחיקה) ושימוש בסל ובהזמנה.</summary>
public interface ICouponRepository
{
    /// <summary>עמוד של קופונים לפי הסינון, החדשים קודם.</summary>
    Task<Page<AdminCouponListRow>> QueryAsync(AdminCouponFilter filter, CancellationToken ct);

    /// <summary>קופון לפי מזהה, לקריאה (עם מספר ההזמנות), או null.</summary>
    Task<AdminCouponListRow?> GetAsync(int id, CancellationToken ct);

    /// <summary>קופון לעדכון או למחיקה, או null.</summary>
    Task<Coupon?> FindForUpdateAsync(int id, CancellationToken ct);

    /// <summary>קופון לפי קוד מנורמל, לקריאה, או null.</summary>
    Task<CouponRow?> FindByCodeAsync(string normalizedCode, CancellationToken ct);

    /// <summary>הקופונים לפי מזהים, לעדכון ספירת השימוש באותה שמירה של ההזמנה (אותו DbContext).</summary>
    Task<IReadOnlyList<Coupon>> FindTrackedAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>כמה הזמנות השתמשו בקופון (אז הוא לא נמחק, רק מושבת).</summary>
    Task<int> CountOrdersAsync(int couponId, CancellationToken ct);

    /// <summary>מוסיף קופון חדש.</summary>
    void Add(Coupon coupon);

    /// <summary>מוחק קופון (הסלים שבחרו בו מאבדים אותו, SetNull).</summary>
    void Remove(Coupon coupon);

    /// <summary>שומר. false כשהקופון השתנה במקביל (RowVersion) או שהקוד נתפס באותו רגע; אז השינויים נזרקים.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>שוכח את מה שנטען, לפני ניסיון חוזר.</summary>
    void ClearTracking();
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class CouponRepository(AppDbContext db) : ICouponRepository
{
    /// <summary>סינון ומיון במסד, Projection לשורה, ואז עמוד אחד.</summary>
    public Task<Page<AdminCouponListRow>> QueryAsync(AdminCouponFilter filter, CancellationToken ct)
    {
        var query = db.Coupons.AsNoTracking();
        if (!string.IsNullOrEmpty(filter.CodePrefix))
        {
            query = query.Where(c => c.NormalizedCode.StartsWith(filter.CodePrefix));
        }

        var now = filter.NowUtc;
        query = filter.ActiveNow switch
        {
            true => query.Where(c => c.IsActive && (c.ValidFrom == null || c.ValidFrom <= now) && (c.ValidTo == null || c.ValidTo > now)
                                     && (c.UsageLimit == null || c.UsedCount < c.UsageLimit)),
            false => query.Where(c => !c.IsActive || c.ValidFrom > now || c.ValidTo <= now || c.UsedCount >= c.UsageLimit),
            _ => query,
        };

        return Project(query.OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id))
            .ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>לפי המפתח הראשי.</summary>
    public Task<AdminCouponListRow?> GetAsync(int id, CancellationToken ct) =>
        Project(db.Coupons.AsNoTracking().Where(c => c.Id == id)).FirstOrDefaultAsync(ct);

    /// <summary>לפי המפתח הראשי, עם מעקב.</summary>
    public Task<Coupon?> FindForUpdateAsync(int id, CancellationToken ct) =>
        db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct);

    /// <summary>לפי האינדקס הייחודי על NormalizedCode.</summary>
    public Task<CouponRow?> FindByCodeAsync(string normalizedCode, CancellationToken ct) =>
        db.Coupons.AsNoTracking().Where(c => c.NormalizedCode == normalizedCode)
            .Select(c => new CouponRow(c.Id, c.Code, c.Type, c.Value, c.MinOrderAmount, c.CategoryId, c.ValidFrom, c.ValidTo,
                c.UsageLimit, c.UsedCount, c.IsActive))
            .FirstOrDefaultAsync(ct);

    /// <summary>לפי המפתח הראשי, עם מעקב.</summary>
    public async Task<IReadOnlyList<Coupon>> FindTrackedAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : await db.Coupons.Where(c => ids.Contains(c.Id)).ToListAsync(ct);

    /// <summary>לפי האינדקס על Orders.CouponId.</summary>
    public Task<int> CountOrdersAsync(int couponId, CancellationToken ct) =>
        db.Orders.CountAsync(o => o.CouponId == couponId, ct);

    /// <summary>מסמן להוספה.</summary>
    public void Add(Coupon coupon) => db.Coupons.Add(coupon);

    /// <summary>מסמן למחיקה.</summary>
    public void Remove(Coupon coupon) => db.Coupons.Remove(coupon);

    /// <summary>RowVersion או קוד כפול (2601/2627) = false; כל שגיאה אחרת נזרקת.</summary>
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
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();

    /// <summary>הקופון לשורה ברשימה, עם שם הקטגוריה ומספר ההזמנות.</summary>
    private IQueryable<AdminCouponListRow> Project(IQueryable<Coupon> query) =>
        query.Select(c => new AdminCouponListRow(c.Id, c.Code, c.Type, c.Value, c.MinOrderAmount, c.CategoryId,
            c.Category != null ? c.Category.Name : null, c.ValidFrom, c.ValidTo, c.UsageLimit, c.UsedCount, c.IsActive,
            db.Orders.Count(o => o.CouponId == c.Id), c.UpdatedAt, c.RowVersion));
}
