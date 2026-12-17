using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>סדר רשימת המוצרים בניהול.</summary>
public enum AdminProductSort { UpdatedAt, CreatedAt, Name, Sku, Price }

/// <summary>סינון לפי מלאי: הכול, יש במלאי (אפשר לקנות), או אזל.</summary>
public enum AdminStockFilter { All, InStock, OutOfStock }

/// <summary>סינון, חיפוש, מיון ודפדוף של רשימת המוצרים בניהול (F26, R9). הכול מתורגם לשאילתה אחת במסד.</summary>
public sealed record AdminProductFilter
{
    /// <summary>שם (מילים) או תחילת מק"ט, דרך אותו חיפוש של האתר.</summary>
    public string? Search { get; init; }

    /// <summary>הקטגוריה ותתי-הקטגוריות שלה (שיוך או קטגוריה ראשית). null = כל הקטגוריות.</summary>
    public IReadOnlyCollection<int>? CategoryIds { get; init; }

    /// <summary>הסטטוסים שמוצגים. ריק = כל הסטטוסים (כולל טיוטות ומוסתרים).</summary>
    public IReadOnlyCollection<ProductStatus> Statuses { get; init; } = [];

    public AdminStockFilter Stock { get; init; }
    public AdminProductSort Sort { get; init; }
    public bool Descending { get; init; } = true;
    public int Skip { get; init; }
    public int Take { get; init; }
}

/// <summary>
/// שורה ברשימת המוצרים בניהול. TrackedStock = סכום המלאי של הווריאציות עם מעקב מלאי (null כשאין כאלה);
/// HasMadeToOrder = יש וריאציה בייצור לפי הזמנה (בלי מעקב).
/// </summary>
public sealed record AdminProductListRow(
    int Id,
    string Name,
    string Sku,
    string Slug,
    string? MainImageUrl,
    int PrimaryCategoryId,
    string PrimaryCategoryName,
    SaleType SaleType,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? EffectiveMinPrice,
    bool IsOnSale,
    bool IsInStock,
    int? TrackedStock,
    bool HasMadeToOrder,
    ProductStatus Status,
    DateTime UpdatedAt,
    string? UpdatedBy,
    byte[] RowVersion);

/// <summary>
/// תוצאת שמירה: נשמר; התנגשות RowVersion; המסד דחה את השינוי (מפתח כפול, וב-Bulk גם קשר שנמחק); או, בשמירה מהטופס,
/// קשר שנמחק באותו רגע (קטגוריה, מותג, מוצר קשור או ערך).
/// </summary>
public enum ProductSaveResult { Saved, Concurrency, Rejected, Missing }

/// <summary>גישה למוצרים בממשק הניהול: רשימה, ועדכון ומחיקה של מוצר אחד בפעולות Bulk (F26, R8).</summary>
public interface IAdminProductRepository
{
    /// <summary>עמוד אחד של מוצרים לפי הסינון, עם הספירה הכוללת. הכול במסד.</summary>
    Task<Page<AdminProductListRow>> QueryAsync(AdminProductFilter filter, CancellationToken ct);

    /// <summary>מוצר עם הווריאציות, אפשרויות המחיר והקטגוריות, לעדכון. null אם אין כזה.</summary>
    Task<Product?> FindForUpdateAsync(int id, CancellationToken ct);

    /// <summary>
    /// שורת המוצר בלבד, למחיקה: הווריאציות והשאר נמחקים ב-Cascade במסד, ולכן נבדק רק ה-RowVersion של המוצר (שינוי מלאי
    /// בווריאציה באותו רגע לא מכשיל את המחיקה). null אם אין כזה.
    /// </summary>
    Task<Product?> FindForDeleteAsync(int id, CancellationToken ct);

    /// <summary>המצב הנוכחי של מוצר (סטטוס ו-RowVersion) לדיווח על התנגשות, או null.</summary>
    Task<(ProductStatus Status, byte[] RowVersion)?> GetStateAsync(int id, CancellationToken ct);

    /// <summary>
    /// מכין מחיקה של מוצר (D38): שורות ההזמנה שומרות את השם והמחיר אבל מאבדות את הקישור, ומוצרים שהמליצו עליו מפסיקים.
    /// הווריאציות, הערכים, התמונות והשורות בסלים נמחקים עם המוצר (Cascade). צריך לרוץ בטרנזקציה עם המחיקה עצמה.
    /// </summary>
    Task DetachForDeleteAsync(int productId, CancellationToken ct);

    /// <summary>מוחק מוצר (עם בדיקת RowVersion).</summary>
    void Remove(Product product);

    /// <summary>
    /// רושם הפניה 301 מכתובת ישנה לחדשה. הפניות קיימות לכתובת הישנה עוברות לחדשה (בלי שרשרת), והפניה מהכתובת החדשה
    /// נמחקת: תמיד כשהיא מפנה לעצמה (לולאה), ושל מוצר אחר רק כש-takeOverNewPath (הכתובת החדשה מוצגת באתר; טיוטה לא
    /// מוחקת הפניה חיה).
    /// </summary>
    Task AddRedirectAsync(string oldPath, string newPath, DateTime nowUtc, CancellationToken ct, bool takeOverNewPath = true);

    /// <summary>
    /// שומר. Concurrency כשהמוצר או וריאציה שלו השתנו במקביל; Rejected כשהמסד דחה את השינוי (למשל אותה קטגוריה נוספה
    /// במקביל, או קטגוריה נמחקה באותו רגע). בשני המקרים השינויים נזרקים, והשאר ב-Bulk ממשיכים.
    /// </summary>
    Task<ProductSaveResult> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>שוכח את כל מה שנטען, כדי שהפריט הבא יתחיל מנתונים טריים.</summary>
    void ClearTracking();

    /// <summary>
    /// מוצר עם כל מה ששייך לו, לטופס העריכה (T-42): קטגוריות, וריאציות עם הערכים שלהן, אפשרויות מחיר, תוספות, מאפיינים,
    /// תמונות ומוצרים קשורים. tracking = false לקריאה בלבד. null אם אין כזה.
    /// </summary>
    Task<Product?> FindForEditAsync(int id, bool tracking, CancellationToken ct);

    /// <summary>מוסיף מוצר חדש (נשמר ב-TrySaveInTransactionAsync).</summary>
    void Add(Product product);

    /// <summary>
    /// המק"טים (מנורמלים) מתוך skus שכבר תפוסים במוצר אחר או בווריאציה של מוצר אחר. exceptProductId = המוצר שנערך, כדי
    /// שהמק"טים שלו עצמו לא ייחשבו תפוסים.
    /// </summary>
    Task<IReadOnlyList<string>> FindTakenSkusAsync(IReadOnlyCollection<string> skus, int? exceptProductId, CancellationToken ct);

    /// <summary>ה-Slugs של מוצרים (חוץ מ-exceptProductId) שמתחילים ב-prefix, כדי לבחור Slug פנוי (sofa, sofa-2...).</summary>
    Task<IReadOnlyList<string>> FindSlugsStartingWithAsync(string prefix, int? exceptProductId, CancellationToken ct);

    /// <summary>
    /// ה-Slugs שמתחילים ב-prefix ויש מהם הפניה (כתובות ישנות של מוצרים אחרים), כדי שכתובת שנוצרת אוטומטית לא תסתיר
    /// הפניה חיה.
    /// </summary>
    Task<IReadOnlyList<string>> FindRedirectedSlugsStartingWithAsync(string prefix, CancellationToken ct);

    /// <summary>המזהים מתוך ids שיש להם מוצר.</summary>
    Task<IReadOnlyList<int>> FindExistingIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>האם יש מותג כזה.</summary>
    Task<bool> BrandExistsAsync(int brandId, CancellationToken ct);

    /// <summary>
    /// לפני מחיקת וריאציות מהטופס: שורות ההזמנה שלהן מאבדות את הקישור (השם, המק"ט והמחיר נשמרים בהזמנה). השורות בסלים
    /// נמחקות עם הווריאציה (Cascade). צריך לרוץ בטרנזקציה עם השמירה.
    /// </summary>
    Task DetachVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct);

    /// <summary>מוחק הפניות מהכתובת path, כדי שמוצר שמקבל אותה יוצג ולא יופנה.</summary>
    Task RemoveRedirectsFromAsync(string path, CancellationToken ct);

    /// <summary>
    /// שומר כחלק מטרנזקציה. Concurrency כשהמוצר או וריאציה שלו השתנו במקביל; Rejected רק כשמק"ט או Slug נתפסו באותו רגע
    /// (אינדקס ייחודי) או שקשר נמחק במקביל (מפתח זר). כל שגיאה אחרת (למשל Deadlock) נזרקת, וה-Execution Strategy מריץ שוב.
    /// </summary>
    Task<ProductSaveResult> TrySaveInTransactionAsync(CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminProductRepository(AppDbContext db) : IAdminProductRepository
{
    /// <summary>
    /// סינון (קטגוריה דרך ProductCategories או הקטגוריה הראשית, סטטוס, מלאי, חיפוש), מיון יציב לפי Id בסוף, Projection
    /// לשורה, ורק אז ספירה ועמוד אחד.
    /// </summary>
    public Task<Page<AdminProductListRow>> QueryAsync(AdminProductFilter filter, CancellationToken ct)
    {
        var query = db.Products.AsNoTracking();

        if (filter.CategoryIds is { } categoryIds)
        {
            query = query.Where(p => categoryIds.Contains(p.PrimaryCategoryId)
                                     || p.Categories.Any(c => categoryIds.Contains(c.CategoryId)));
        }

        if (filter.Statuses.Count > 0)
        {
            var statuses = filter.Statuses;
            // כקבועים, כמו ברשימת ההזמנות (T-52): שלושה סטטוסים בלבד, ולכן מעט תוכניות ב-Cache.
            var ordered = statuses.Distinct().Order().ToList();
            query = query.Where(p => EF.Constant(ordered).Contains(p.Status));
        }

        query = filter.Stock switch
        {
            AdminStockFilter.InStock => query.Where(p => p.IsInStock),
            AdminStockFilter.OutOfStock => query.Where(p => !p.IsInStock),
            _ => query,
        };

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            query = ProductRepository.SearchText(query, filter.Search);
        }

        var sorted = (filter.Sort, filter.Descending) switch
        {
            (AdminProductSort.Name, false) => query.OrderBy(p => p.Name).ThenBy(p => p.Id),
            (AdminProductSort.Name, true) => query.OrderByDescending(p => p.Name).ThenByDescending(p => p.Id),
            (AdminProductSort.Sku, false) => query.OrderBy(p => p.NormalizedSku).ThenBy(p => p.Id),
            (AdminProductSort.Sku, true) => query.OrderByDescending(p => p.NormalizedSku).ThenByDescending(p => p.Id),
            // מוצר בלי מחיר ("לפי הצעה") תמיד בסוף.
            (AdminProductSort.Price, false) => query.OrderBy(p => p.EffectiveMinPrice == null)
                .ThenBy(p => p.EffectiveMinPrice).ThenBy(p => p.Id),
            (AdminProductSort.Price, true) => query.OrderBy(p => p.EffectiveMinPrice == null)
                .ThenByDescending(p => p.EffectiveMinPrice).ThenByDescending(p => p.Id),
            (AdminProductSort.CreatedAt, false) => query.OrderBy(p => p.CreatedAt).ThenBy(p => p.Id),
            (AdminProductSort.CreatedAt, true) => query.OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id),
            (_, false) => query.OrderBy(p => p.UpdatedAt).ThenBy(p => p.Id),
            _ => query.OrderByDescending(p => p.UpdatedAt).ThenByDescending(p => p.Id),
        };

        return sorted
            .Select(p => new AdminProductListRow(
                p.Id,
                p.Name,
                p.Sku,
                p.Slug,
                p.Images.OrderByDescending(i => i.IsMain).ThenBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(),
                p.PrimaryCategoryId,
                p.PrimaryCategory.Name,
                p.SaleType,
                p.MinPrice,
                p.MaxPrice,
                p.EffectiveMinPrice,
                p.MinSalePrice != null,
                p.IsInStock,
                p.Variants.Where(v => v.Stock != null).Sum(v => (int?)v.Stock),
                p.Variants.Any(v => v.Stock == null),
                p.Status,
                p.UpdatedAt,
                p.UpdatedBy,
                p.RowVersion))
            .ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>Split Query: המוצר, הווריאציות, אפשרויות המחיר והשיוכים לקטגוריות.</summary>
    public Task<Product?> FindForUpdateAsync(int id, CancellationToken ct) =>
        db.Products
            .AsSplitQuery()
            .Include(p => p.Variants)
            .Include(p => p.PriceOptions)
            .Include(p => p.Categories)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>לפי המפתח הראשי, בלי Include.</summary>
    public Task<Product?> FindForDeleteAsync(int id, CancellationToken ct) =>
        db.Products.FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>שאילתה קטנה לפי המפתח הראשי.</summary>
    public async Task<(ProductStatus Status, byte[] RowVersion)?> GetStateAsync(int id, CancellationToken ct)
    {
        var state = await db.Products.AsNoTracking().Where(p => p.Id == id)
            .Select(p => new { p.Status, p.RowVersion }).FirstOrDefaultAsync(ct);
        return state is null ? null : (state.Status, state.RowVersion);
    }

    /// <summary>שתי פעולות במסד, בלי לטעון את השורות.</summary>
    public async Task DetachForDeleteAsync(int productId, CancellationToken ct)
    {
        await db.OrderItems.Where(i => i.ProductId == productId)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ProductId, (int?)null).SetProperty(i => i.VariantId, (int?)null), ct);
        await db.RelatedProducts.Where(r => r.RelatedProductId == productId).ExecuteDeleteAsync(ct);
    }

    /// <summary>מסמן למחיקה.</summary>
    public void Remove(Product product) => db.Products.Remove(product);

    /// <summary>שתי פעולות במסד, ואז הוספה שנשמרת ב-SaveChanges.</summary>
    public async Task AddRedirectAsync(string oldPath, string newPath, DateTime nowUtc, CancellationToken ct,
        bool takeOverNewPath = true)
    {
        await db.UrlRedirects.Where(r => r.NewPath == oldPath)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.NewPath, newPath), ct);
        await db.UrlRedirects
            .Where(r => r.OldPath == oldPath || r.OldPath == newPath && (takeOverNewPath || r.NewPath == newPath))
            .ExecuteDeleteAsync(ct);
        db.UrlRedirects.Add(new UrlRedirect { OldPath = oldPath, NewPath = newPath, CreatedAt = nowUtc });
    }

    /// <summary>בכל כישלון ה-ChangeTracker מתנקה, כדי שהניסיון או המוצר הבא יטענו נתונים טריים.</summary>
    public async Task<ProductSaveResult> TrySaveChangesAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return ProductSaveResult.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ProductSaveResult.Concurrency;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return ProductSaveResult.Rejected;
        }
    }

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();

    /// <summary>Split Query על כל הגרף של המוצר, לפי הסדר של כל רשימה.</summary>
    public Task<Product?> FindForEditAsync(int id, bool tracking, CancellationToken ct)
    {
        var query = tracking ? db.Products : db.Products.AsNoTracking();
        return query
            .AsSplitQuery()
            .Include(p => p.Categories)
            .Include(p => p.Variants.OrderBy(v => v.SortOrder).ThenBy(v => v.Id)).ThenInclude(v => v.AttributeValues)
            .Include(p => p.PriceOptions.OrderBy(o => o.SortOrder).ThenBy(o => o.Id))
            .Include(p => p.Addons.OrderBy(a => a.SortOrder).ThenBy(a => a.Id))
            .Include(p => p.AttributeValues.OrderBy(v => v.Id))
            .Include(p => p.Images.OrderBy(i => i.SortOrder).ThenBy(i => i.Id))
            .Include(p => p.RelatedProducts.OrderBy(r => r.SortOrder))
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    /// <summary>מסמן להוספה.</summary>
    public void Add(Product product) => db.Products.Add(product);

    /// <summary>שתי שאילתות קטנות לפי אינדקס המק"ט, במוצרים ובווריאציות.</summary>
    public async Task<IReadOnlyList<string>> FindTakenSkusAsync(IReadOnlyCollection<string> skus, int? exceptProductId,
        CancellationToken ct)
    {
        if (skus.Count == 0)
        {
            return [];
        }

        // NormalizedSku != "" במפורש, כדי ש-SQL Server ישתמש באינדקס המסונן (D39).
        var inProducts = await db.Products.AsNoTracking()
            .Where(p => p.NormalizedSku != "" && skus.Contains(p.NormalizedSku) && p.Id != exceptProductId)
            .Select(p => p.NormalizedSku).ToListAsync(ct);
        var inVariants = await db.ProductVariants.AsNoTracking()
            .Where(v => v.NormalizedSku != "" && skus.Contains(v.NormalizedSku) && v.ProductId != exceptProductId)
            .Select(v => v.NormalizedSku).ToListAsync(ct);
        return inProducts.Concat(inVariants).Distinct().ToList();
    }

    /// <summary>לפי האינדקס הייחודי על Slug.</summary>
    public async Task<IReadOnlyList<string>> FindSlugsStartingWithAsync(string prefix, int? exceptProductId, CancellationToken ct) =>
        await db.Products.AsNoTracking()
            .Where(p => p.Slug.StartsWith(prefix) && p.Id != exceptProductId)
            .Select(p => p.Slug).ToListAsync(ct);

    /// <summary>לפי האינדקס הייחודי על OldPath.</summary>
    public async Task<IReadOnlyList<string>> FindRedirectedSlugsStartingWithAsync(string prefix, CancellationToken ct)
    {
        var pathPrefix = ProductPathPrefix + prefix;
        return await db.UrlRedirects.AsNoTracking()
            .Where(r => r.OldPath.StartsWith(pathPrefix))
            .Select(r => r.OldPath.Substring(ProductPathPrefix.Length))
            .ToListAsync(ct);
    }

    /// <summary>הקידומת של כתובת מוצר בטבלת ההפניות (כמו ProductPaths ב-BL).</summary>
    private const string ProductPathPrefix = "/product/";

    /// <summary>לפי המפתח הראשי.</summary>
    public async Task<IReadOnlyList<int>> FindExistingIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);

    /// <summary>לפי המפתח הראשי.</summary>
    public Task<bool> BrandExistsAsync(int brandId, CancellationToken ct) => db.Brands.AnyAsync(b => b.Id == brandId, ct);

    /// <summary>פעולה אחת במסד, בלי לטעון את השורות.</summary>
    public async Task DetachVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct)
    {
        if (variantIds.Count > 0)
        {
            await db.OrderItems.Where(i => i.VariantId != null && variantIds.Contains(i.VariantId.Value))
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.VariantId, (int?)null), ct);
        }
    }

    /// <summary>פעולה אחת במסד.</summary>
    public Task RemoveRedirectsFromAsync(string path, CancellationToken ct) =>
        db.UrlRedirects.Where(r => r.OldPath == path).ExecuteDeleteAsync(ct);

    /// <summary>אינדקס ייחודי (2601/2627) = Rejected; מפתח זר (547) = Missing; RowVersion = Concurrency; השאר נזרק.</summary>
    public async Task<ProductSaveResult> TrySaveInTransactionAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return ProductSaveResult.Saved;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ProductSaveResult.Concurrency;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 or 547 } sql)
        {
            db.ChangeTracker.Clear();
            return sql.Number == 547 ? ProductSaveResult.Missing : ProductSaveResult.Rejected;
        }
    }
}
