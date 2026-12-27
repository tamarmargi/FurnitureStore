using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>גישה לסלים: סל לאורח לפי טוקן ולמחובר לפי משתמש, ונתוני הווריאציות לתמחור.</summary>
public interface ICartRepository
{
    /// <summary>הסל של המשתמש, עם השורות, לעדכון. null אם אין לו סל.</summary>
    Task<Cart?> FindByUserAsync(int userId, CancellationToken ct);

    /// <summary>האם המשתמש עדיין קיים (עוגייה במכשיר אחר תקפה עד 5 דקות אחרי מחיקת החשבון, D81).</summary>
    Task<bool> UserExistsAsync(int userId, CancellationToken ct);

    /// <summary>סל האורח לפי הטוקן מהעוגייה, עם השורות, לעדכון. null אם אין סל כזה (או שנמחק אחרי 30 יום).</summary>
    Task<Cart?> FindByGuestTokenAsync(Guid token, CancellationToken ct);

    /// <summary>שורות הסל לקריאה בלבד. רשימה ריקה כשאין סל.</summary>
    Task<IReadOnlyList<CartItemRow>> GetItemsAsync(int? userId, Guid? guestToken, CancellationToken ct);

    /// <summary>נתוני התמחור של הווריאציות שהתבקשו. וריאציה שלא קיימת לא תופיע.</summary>
    Task<IReadOnlyList<CartVariantRow>> GetVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct);

    /// <summary>
    /// מעביר את ההזמנות שממתינות לתשלום מסל אחד לאחר (באיחוד סל אורח לסל החשבון), כדי שהזמנה חדשה מהסל המאוחד תחליף
    /// אותן ותחזיר את השימוש בקופון שלהן. פעולה אחת במסד.
    /// </summary>
    Task MovePendingOrdersAsync(int fromCartId, int toCartId, CancellationToken ct);

    /// <summary>
    /// הקופון שהלקוח הזין בסל (F32), לקריאה, או null. UsedCount לא כולל הזמנות של הסל הזה שעוד ממתינות לתשלום: הזמנה
    /// חוזרת מאותו סל מחליפה אותן, ולכן השימוש שלהן לא נחשב "תפוס" עבור הסל עצמו (D41).
    /// </summary>
    Task<CouponRow?> GetCouponAsync(int? userId, Guid? guestToken, CancellationToken ct);

    /// <summary>מוסיף סל חדש (נשמר ב-SaveChangesAsync).</summary>
    void Add(Cart cart);

    /// <summary>מוחק סל עם השורות שלו (נשמר ב-SaveChangesAsync).</summary>
    void Remove(Cart cart);

    /// <summary>
    /// שומר את כל השינויים בסלים שנטענו. false כשבקשה מקבילה שינתה את אותו סל או יצרה אותו קודם (RowVersion או
    /// אינדקס ייחודי); אז הנתונים שנטענו נזרקים, והקורא טוען מחדש ומנסה שוב.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>מוחק סלי אורח שלא השתנו מאז cutoffUtc. מחזיר כמה נמחקו.</summary>
    Task<int> DeleteGuestCartsOlderThanAsync(DateTime cutoffUtc, CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class CartRepository(AppDbContext db) : ICartRepository
{
    /// <summary>שאילתה אחת עם השורות.</summary>
    public Task<Cart?> FindByUserAsync(int userId, CancellationToken ct) =>
        db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.UserId == userId, ct);

    /// <summary>לפי המפתח הראשי.</summary>
    public Task<bool> UserExistsAsync(int userId, CancellationToken ct) => db.Users.AnyAsync(u => u.Id == userId, ct);

    /// <summary>שאילתה אחת עם השורות.</summary>
    public Task<Cart?> FindByGuestTokenAsync(Guid token, CancellationToken ct) =>
        db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.AnonymousToken == token, ct);

    /// <summary>לפי המשתמש כשהוא מחובר, אחרת לפי הטוקן. השורות לפי סדר ההוספה.</summary>
    public async Task<IReadOnlyList<CartItemRow>> GetItemsAsync(int? userId, Guid? guestToken, CancellationToken ct)
    {
        if (userId is null && guestToken is null)
        {
            return [];
        }

        return await db.CartItems
            .AsNoTracking()
            .Where(i => userId != null ? i.Cart.UserId == userId : i.Cart.AnonymousToken == guestToken)
            .OrderBy(i => i.CreatedAt)
            .ThenBy(i => i.Id)
            .Select(i => new CartItemRow(i.Id, i.VariantId, i.Quantity, i.AddonIds, i.PriceOptionIds))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Projection אחד, מפוצל לשאילתה לכל רשימה (AsSplitQuery). התמונה: תמונה של אחד מערכי הווריאציה (צבע) קודם,
    /// אחרת התמונה הראשית.
    /// </summary>
    public async Task<IReadOnlyList<CartVariantRow>> GetVariantsAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct)
    {
        if (variantIds.Count == 0)
        {
            return [];
        }

        return await db.ProductVariants
            .AsNoTracking()
            .AsSplitQuery()
            .Where(v => variantIds.Contains(v.Id))
            .Select(v => new CartVariantRow
            {
                VariantId = v.Id,
                Sku = v.Sku,
                Price = v.Price,
                SalePrice = v.SalePrice,
                Stock = v.Stock,
                IsAvailable = v.IsAvailable,
                ProductId = v.ProductId,
                ProductName = v.Product.Name,
                Slug = v.Product.Slug,
                Status = v.Product.Status,
                SaleType = v.Product.SaleType,
                DeliveryFee = v.Product.DeliveryFee,
                CategoryIds = v.Product.Categories.Select(c => c.CategoryId).ToList(),
                ImageUrl = v.Product.Images
                    .OrderByDescending(i => v.AttributeValues.Any(a => a.OptionId == i.OptionId))
                    .ThenByDescending(i => i.IsMain)
                    .ThenBy(i => i.SortOrder)
                    .Select(i => i.Url)
                    .FirstOrDefault(),
                VariantValues = v.AttributeValues
                    .OrderBy(a => a.AttributeId)
                    .Select(a => new CartChoiceRow(a.Attribute.Name, a.Option.Label))
                    .ToList(),
                Addons = v.Product.Addons
                    .OrderBy(a => a.SortOrder)
                    .ThenBy(a => a.Id)
                    .Select(a => new CartAddonRow(a.Id, a.Name, a.PriceDelta, a.IsActive))
                    .ToList(),
                PriceOptions = v.Product.PriceOptions
                    .OrderBy(o => o.SortOrder)
                    .ThenBy(o => o.OptionId)
                    .Select(o => new CartPriceOptionRow(o.AttributeId, o.Attribute.Name, o.OptionId, o.Option.Label,
                        o.PriceDelta, o.IsAvailable))
                    .ToList(),
            })
            .ToListAsync(ct);
    }

    /// <summary>מוסיף ל-ChangeTracker.</summary>
    public void Add(Cart cart) => db.Carts.Add(cart);

    /// <summary>עדכון אחד במסד, בלי לטעון את ההזמנות.</summary>
    public Task MovePendingOrdersAsync(int fromCartId, int toCartId, CancellationToken ct) =>
        db.Orders.Where(o => o.CartId == fromCartId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CartId, (int?)toCartId), ct);

    /// <summary>שאילתה אחת: הסל של הלקוח, הקופון שלו, ומספר ההזמנות הממתינות של הסל עם הקופון.</summary>
    public async Task<CouponRow?> GetCouponAsync(int? userId, Guid? guestToken, CancellationToken ct)
    {
        if (userId is null && guestToken is null)
        {
            return null;
        }

        return await db.Carts.AsNoTracking()
            .Where(c => userId != null ? c.UserId == userId : c.AnonymousToken == guestToken)
            .Where(c => c.Coupon != null)
            .Select(c => new CouponRow(c.Coupon!.Id, c.Coupon.Code, c.Coupon.Type, c.Coupon.Value, c.Coupon.MinOrderAmount,
                c.Coupon.CategoryId, c.Coupon.ValidFrom, c.Coupon.ValidTo, c.Coupon.UsageLimit,
                c.Coupon.UsedCount - db.Orders.Count(o => o.CartId == c.Id && o.CouponId == c.CouponId
                                                          && o.Status == OrderStatus.PendingPayment),
                c.Coupon.IsActive))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>מסמן למחיקה; השורות נמחקות ב-Cascade.</summary>
    public void Remove(Cart cart) => db.Carts.Remove(cart);

    /// <summary>
    /// שומר בטרנזקציה אחת (SaveChanges). התנגשות: DbUpdateConcurrencyException, או הפרת אינדקס ייחודי
    /// (2601/2627, סל שנוצר במקביל לאותו משתמש). פרטי SQL Server נשארים כאן, ב-DAL.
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

    /// <summary>מחיקה אחת במסד (ExecuteDelete); השורות נמחקות ב-Cascade של המפתח הזר.</summary>
    public Task<int> DeleteGuestCartsOlderThanAsync(DateTime cutoffUtc, CancellationToken ct) =>
        db.Carts
            .Where(c => c.UserId == null && c.UpdatedAt < cutoffUtc)
            .ExecuteDeleteAsync(ct);
}
