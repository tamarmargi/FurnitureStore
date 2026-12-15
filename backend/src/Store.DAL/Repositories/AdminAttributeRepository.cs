using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>מאפיין ברשימת הספרייה. ProductCount = מוצרים שמשתמשים בו (ערך, וריאציה או אפשרות מחיר).</summary>
public sealed record AdminAttributeRow(
    int Id,
    string Code,
    string Name,
    AttributeDataType DataType,
    string? Unit,
    bool IsActive,
    int OptionCount,
    int CategoryCount,
    int ProductCount,
    byte[] RowVersion);

/// <summary>קטגוריה שהמאפיין משויך אליה.</summary>
public sealed record AttributeCategoryRow(int CategoryId, string Name);

/// <summary>שיוך מאפיין לקטגוריה, עם פרטי המאפיין, לתצוגה ולטופס המוצר.</summary>
public sealed record CategoryBindingRow(
    int CategoryId,
    int AttributeId,
    string Code,
    string Name,
    AttributeDataType DataType,
    string? Unit,
    bool AttributeIsActive,
    bool IsRequired,
    bool IsFilter,
    AttributeUsage Usage,
    bool ShowInSpecs,
    int SortOrder);

/// <summary>ערך של מאפיין לטופס המוצר.</summary>
public sealed record OptionRow(int Id, int AttributeId, string Label, string? HexColor, string? SwatchUrl, bool IsActive, int SortOrder);

/// <summary>
/// גישה לספריית המאפיינים ולשיוך מאפיינים לקטגוריות (F03, F07, F27): רשימה, פרטים, עריכה, ספירת שימוש במוצרים.
/// </summary>
public interface IAdminAttributeRepository
{
    /// <summary>כל המאפיינים לפי שם, עם מספר הערכים, הקטגוריות והמוצרים. הספרייה קטנה (עשרות עד מאות).</summary>
    Task<IReadOnlyList<AdminAttributeRow>> ListAsync(CancellationToken ct);

    /// <summary>מאפיין עם הערכים שלו לקריאה בלבד, או null.</summary>
    Task<CatalogAttribute?> GetAsync(int id, CancellationToken ct);

    /// <summary>מאפיין עם הערכים שלו לעדכון, או null.</summary>
    Task<CatalogAttribute?> FindForUpdateAsync(int id, CancellationToken ct);

    /// <summary>כמה מוצרים משתמשים בכל ערך של המאפיין (לפי מזהה ערך). ערך שלא בשימוש לא מופיע.</summary>
    Task<IReadOnlyDictionary<int, int>> CountOptionUsageAsync(int attributeId, CancellationToken ct);

    /// <summary>כמה מוצרים משתמשים במאפיין: ערך, וריאציה או אפשרות מחיר.</summary>
    Task<int> CountProductUsageAsync(int attributeId, CancellationToken ct);

    /// <summary>הקטגוריות שהמאפיין משויך אליהן.</summary>
    Task<IReadOnlyList<AttributeCategoryRow>> GetCategoriesAsync(int attributeId, CancellationToken ct);

    /// <summary>האם הקוד כבר בשימוש.</summary>
    Task<bool> CodeExistsAsync(string code, CancellationToken ct);

    /// <summary>מוסיף מאפיין.</summary>
    void Add(CatalogAttribute attribute);

    /// <summary>מוחק מאפיין (הערכים ושיוכי הקטגוריות נמחקים איתו).</summary>
    void Remove(CatalogAttribute attribute);

    /// <summary>מוחק ערך.</summary>
    void RemoveOption(AttributeOption option);

    /// <summary>השיוכים של הקטגוריות האלה, עם פרטי המאפיין, לפי הסדר.</summary>
    Task<IReadOnlyList<CategoryBindingRow>> GetBindingsAsync(IReadOnlyCollection<int> categoryIds, CancellationToken ct);

    /// <summary>הערכים של המאפיינים האלה, לפי הסדר.</summary>
    Task<IReadOnlyList<OptionRow>> GetOptionsAsync(IReadOnlyCollection<int> attributeIds, CancellationToken ct);

    /// <summary>השיוכים של המאפיין בכל הקטגוריות, לעדכון (למשל כשמשנים סוג).</summary>
    Task<IReadOnlyList<CategoryAttribute>> GetBindingsOfAttributeForUpdateAsync(int attributeId, CancellationToken ct);

    /// <summary>הקטגוריה עם השיוכים שלה, לעדכון, או null.</summary>
    Task<Category?> FindCategoryWithBindingsAsync(int categoryId, CancellationToken ct);

    /// <summary>השיוכים של המאפיינים האלה בקטגוריות האלה (תתי-קטגוריות), לעדכון.</summary>
    Task<IReadOnlyList<CategoryAttribute>> GetBindingsForUpdateAsync(IReadOnlyCollection<int> categoryIds,
        IReadOnlyCollection<int> attributeIds, CancellationToken ct);

    /// <summary>המאפיינים האלה (לקריאה בלבד), לבדיקת סוג ופעילות בשיוך.</summary>
    Task<IReadOnlyList<CatalogAttribute>> GetManyAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>מוחק שיוך.</summary>
    void RemoveBinding(CategoryAttribute binding);

    /// <summary>
    /// האם מוצר כלשהו משתמש במאפיין כווריאציה או כאפשרות מחיר (D17). categoryIds = רק מוצרים בקטגוריות האלה (שיוך או
    /// קטגוריה ראשית); null = בכל הקטלוג.
    /// </summary>
    Task<bool> HasPriceUsageAsync(int attributeId, IReadOnlyCollection<int>? categoryIds, CancellationToken ct);

    /// <summary>הקטגוריות האלה לעדכון (כדי לקדם את ה-RowVersion שלהן).</summary>
    Task<IReadOnlyList<Category>> GetCategoriesForUpdateAsync(IReadOnlyCollection<int> ids, CancellationToken ct);

    /// <summary>false כשהשורה השתנתה במקביל (RowVersion), או כשקוד או שם ערך נתפסו באותו רגע.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>שוכח את כל מה שנטען, לפני ניסיון חוזר.</summary>
    void ClearTracking();
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminAttributeRepository(AppDbContext db) : IAdminAttributeRepository
{
    /// <summary>שלוש שאילתות: המאפיינים עם ספירת ערכים ושיוכים, והשימוש במוצרים (UNION, בלי כפילויות) מקובץ לפי מאפיין.</summary>
    public async Task<IReadOnlyList<AdminAttributeRow>> ListAsync(CancellationToken ct)
    {
        var usage = await db.ProductAttributeValues.Select(v => new { v.AttributeId, v.ProductId })
            .Union(db.VariantAttributeValues.Select(v => new { v.AttributeId, v.Variant.ProductId }))
            .Union(db.ProductPriceOptions.Select(v => new { v.AttributeId, v.ProductId }))
            .GroupBy(x => x.AttributeId)
            .Select(g => new { AttributeId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.AttributeId, x => x.Count, ct);

        var rows = await db.Attributes.AsNoTracking()
            .OrderBy(a => a.Name).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id, a.Code, a.Name, a.DataType, a.Unit, a.IsActive, a.RowVersion,
                Options = a.Options.Count(),
                Categories = db.CategoryAttributes.Count(ca => ca.AttributeId == a.Id),
            })
            .ToListAsync(ct);

        return rows.Select(a => new AdminAttributeRow(a.Id, a.Code, a.Name, a.DataType, a.Unit, a.IsActive, a.Options,
            a.Categories, usage.GetValueOrDefault(a.Id), a.RowVersion)).ToList();
    }

    /// <summary>עם הערכים, בלי Tracking.</summary>
    public Task<CatalogAttribute?> GetAsync(int id, CancellationToken ct) =>
        db.Attributes.AsNoTracking().Include(a => a.Options).FirstOrDefaultAsync(a => a.Id == id, ct);

    /// <summary>עם הערכים, במעקב.</summary>
    public Task<CatalogAttribute?> FindForUpdateAsync(int id, CancellationToken ct) =>
        db.Attributes.Include(a => a.Options).FirstOrDefaultAsync(a => a.Id == id, ct);

    /// <summary>מזהי ערך ומוצר מכל המקומות (UNION), מקובצים לפי ערך.</summary>
    public async Task<IReadOnlyDictionary<int, int>> CountOptionUsageAsync(int attributeId, CancellationToken ct) =>
        await db.ProductAttributeValues
            .Where(v => v.AttributeId == attributeId && v.OptionId != null)
            .Select(v => new { OptionId = v.OptionId!.Value, v.ProductId })
            .Union(db.VariantAttributeValues.Where(v => v.AttributeId == attributeId)
                .Select(v => new { v.OptionId, v.Variant.ProductId }))
            .Union(db.ProductPriceOptions.Where(v => v.AttributeId == attributeId)
                .Select(v => new { v.OptionId, v.ProductId }))
            .GroupBy(x => x.OptionId)
            .Select(g => new { OptionId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.OptionId, x => x.Count, ct);

    /// <summary>מוצרים שונים מכל המקומות (UNION).</summary>
    public Task<int> CountProductUsageAsync(int attributeId, CancellationToken ct) =>
        db.ProductAttributeValues.Where(v => v.AttributeId == attributeId).Select(v => v.ProductId)
            .Union(db.VariantAttributeValues.Where(v => v.AttributeId == attributeId).Select(v => v.Variant.ProductId))
            .Union(db.ProductPriceOptions.Where(v => v.AttributeId == attributeId).Select(v => v.ProductId))
            .CountAsync(ct);

    /// <summary>לפי האינדקס על CategoryAttributes.AttributeId.</summary>
    public async Task<IReadOnlyList<AttributeCategoryRow>> GetCategoriesAsync(int attributeId, CancellationToken ct) =>
        await db.CategoryAttributes.AsNoTracking()
            .Where(ca => ca.AttributeId == attributeId)
            .OrderBy(ca => ca.Category.Name)
            .Select(ca => new AttributeCategoryRow(ca.CategoryId, ca.Category.Name))
            .ToListAsync(ct);

    /// <summary>לפי האינדקס הייחודי על Code.</summary>
    public Task<bool> CodeExistsAsync(string code, CancellationToken ct) =>
        db.Attributes.AnyAsync(a => a.Code == code, ct);

    /// <summary>מוסיף ל-ChangeTracker.</summary>
    public void Add(CatalogAttribute attribute) => db.Attributes.Add(attribute);

    /// <summary>מסמן למחיקה.</summary>
    public void Remove(CatalogAttribute attribute) => db.Attributes.Remove(attribute);

    /// <summary>מסמן למחיקה.</summary>
    public void RemoveOption(AttributeOption option) => db.AttributeOptions.Remove(option);

    /// <summary>Projection עם פרטי המאפיין.</summary>
    public async Task<IReadOnlyList<CategoryBindingRow>> GetBindingsAsync(IReadOnlyCollection<int> categoryIds,
        CancellationToken ct) =>
        await db.CategoryAttributes.AsNoTracking()
            .Where(ca => categoryIds.Contains(ca.CategoryId))
            .OrderBy(ca => ca.SortOrder).ThenBy(ca => ca.AttributeId)
            .Select(ca => new CategoryBindingRow(ca.CategoryId, ca.AttributeId, ca.Attribute.Code, ca.Attribute.Name,
                ca.Attribute.DataType, ca.Attribute.Unit, ca.Attribute.IsActive, ca.IsRequired, ca.IsFilter, ca.Usage,
                ca.ShowInSpecs, ca.SortOrder))
            .ToListAsync(ct);

    /// <summary>לפי AttributeId ואז SortOrder.</summary>
    public async Task<IReadOnlyList<OptionRow>> GetOptionsAsync(IReadOnlyCollection<int> attributeIds, CancellationToken ct) =>
        await db.AttributeOptions.AsNoTracking()
            .Where(o => attributeIds.Contains(o.AttributeId))
            .OrderBy(o => o.AttributeId).ThenBy(o => o.SortOrder).ThenBy(o => o.Id)
            .Select(o => new OptionRow(o.Id, o.AttributeId, o.Label, o.HexColor, o.SwatchUrl, o.IsActive, o.SortOrder))
            .ToListAsync(ct);

    /// <summary>במעקב.</summary>
    public async Task<IReadOnlyList<CategoryAttribute>> GetBindingsOfAttributeForUpdateAsync(int attributeId,
        CancellationToken ct) =>
        await db.CategoryAttributes.Where(ca => ca.AttributeId == attributeId).ToListAsync(ct);

    /// <summary>במעקב, עם השיוכים.</summary>
    public Task<Category?> FindCategoryWithBindingsAsync(int categoryId, CancellationToken ct) =>
        db.Categories.Include(c => c.CategoryAttributes).FirstOrDefaultAsync(c => c.Id == categoryId, ct);

    /// <summary>במעקב.</summary>
    public async Task<IReadOnlyList<CategoryAttribute>> GetBindingsForUpdateAsync(IReadOnlyCollection<int> categoryIds,
        IReadOnlyCollection<int> attributeIds, CancellationToken ct) =>
        await db.CategoryAttributes
            .Where(ca => categoryIds.Contains(ca.CategoryId) && attributeIds.Contains(ca.AttributeId))
            .ToListAsync(ct);

    /// <summary>בלי Tracking.</summary>
    public async Task<IReadOnlyList<CatalogAttribute>> GetManyAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        await db.Attributes.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync(ct);

    /// <summary>מסמן למחיקה.</summary>
    public void RemoveBinding(CategoryAttribute binding) => db.CategoryAttributes.Remove(binding);

    /// <summary>שתי שאילתות קיום: וריאציות ואפשרויות מחיר, אופציונלית רק של מוצרים בקטגוריות.</summary>
    public async Task<bool> HasPriceUsageAsync(int attributeId, IReadOnlyCollection<int>? categoryIds, CancellationToken ct)
    {
        var products = db.Products.AsQueryable();
        if (categoryIds is not null)
        {
            products = products.Where(p => categoryIds.Contains(p.PrimaryCategoryId)
                                           || p.Categories.Any(c => categoryIds.Contains(c.CategoryId)));
        }

        var productIds = products.Select(p => p.Id);
        return await db.VariantAttributeValues.AnyAsync(v => v.AttributeId == attributeId && productIds.Contains(v.Variant.ProductId), ct)
               || await db.ProductPriceOptions.AnyAsync(o => o.AttributeId == attributeId && productIds.Contains(o.ProductId), ct);
    }

    /// <summary>במעקב.</summary>
    public async Task<IReadOnlyList<Category>> GetCategoriesForUpdateAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        await db.Categories.Where(c => ids.Contains(c.Id)).ToListAsync(ct);

    /// <summary>
    /// התנגשות RowVersion, או קוד או שם ערך כפולים (הפרת אינדקס ייחודי 2601/2627): false, וה-ChangeTracker מתנקה. כל
    /// שגיאה אחרת (למשל Deadlock, שהוא תקלה זמנית) נזרקת הלאה, וה-Execution Strategy מריץ שוב. פרטי SQL Server נשארים
    /// כאן, ב-DAL.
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
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();
}
