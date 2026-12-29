using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>שדות ההזמנה לעמוד הסטטוס של הלקוח.</summary>
public sealed record OrderStatusRow(
    int OrderNumber,
    OrderStatus Status,
    DateTime? PaidAt,
    DateTime CreatedAt,
    decimal Subtotal,
    decimal Discount,
    string? CouponCode,
    decimal DeliveryFee,
    decimal Total,
    int Installments,
    string Email,
    IReadOnlyList<OrderStatusItemRow> Items);

/// <summary>שורת הזמנה לעמוד הסטטוס.</summary>
public sealed record OrderStatusItemRow(string Name, string OptionsSnapshot, int Quantity, decimal LineTotal);

/// <summary>גישה להזמנות לצד הלקוח ולמשימות הרקע: יצירה, וביטול הזמנות שלא שולמו.</summary>
public interface IOrderRepository
{
    /// <summary>מוסיף הזמנה חדשה (נשמרת ב-SaveChangesAsync, ומקבלת מספר הזמנה מה-Sequence).</summary>
    void Add(Order order);

    /// <summary>שומר את השינויים.</summary>
    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>ההזמנה לפי הטוקן הציבורי, לעדכון (פתיחת חלון התשלום מחדש). null אם אין כזו.</summary>
    Task<Order?> FindByPublicTokenAsync(Guid publicToken, CancellationToken ct);

    /// <summary>ההזמנות שממתינות לתשלום ונוצרו מהסל הזה, לעדכון (כדי לבטל אותן כשנוצרת הזמנה חדשה מאותו סל).</summary>
    Task<IReadOnlyList<Order>> GetPendingByCartAsync(int cartId, CancellationToken ct);

    /// <summary>ההזמנה לפי הטוקן הציבורי, אם נוצרה אחרי createdAfterUtc, לקריאה בלבד עם השורות. null אם אין כזו.</summary>
    Task<OrderStatusRow?> GetStatusAsync(Guid publicToken, DateTime createdAfterUtc, CancellationToken ct);

    /// <summary>
    /// עד take הזמנות שממתינות לתשלום, הישנות קודם, לעדכון: שנוצרו לפני cutoffUtc, או לפני openedPaymentCutoffUtc כשכבר
    /// נפתח להן חלון תשלום (שעדיין שמיש, וה-callback שלו אולי עוד ייקלט בהתאמה).
    /// </summary>
    Task<IReadOnlyList<Order>> GetPendingCreatedBeforeAsync(DateTime cutoffUtc, DateTime openedPaymentCutoffUtc, int take,
        CancellationToken ct);

    /// <summary>האם למשתמש יש הזמנה באחד מהסטטוסים (לחסימת מחיקת חשבון כשהזמנה בתהליך).</summary>
    Task<bool> HasUserOrderInAsync(int userId, IReadOnlyCollection<OrderStatus> statuses, CancellationToken ct);

    /// <summary>
    /// שומר את השינויים (גם של סל שנטען באותו DbContext). false כשהזמנה או סל השתנו במקביל (RowVersion), למשל
    /// callback ששילם את ההזמנה באותו רגע; אז השינויים נזרקים.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class OrderRepository(AppDbContext db) : IOrderRepository
{
    /// <summary>מוסיף ל-ChangeTracker, עם השורות והיסטוריית הסטטוס.</summary>
    public void Add(Order order) => db.Orders.Add(order);

    /// <summary>שומר בטרנזקציה אחת (SaveChanges).</summary>
    public Task SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    /// <summary>לפי האינדקס הייחודי על PublicToken.</summary>
    public Task<Order?> FindByPublicTokenAsync(Guid publicToken, CancellationToken ct) =>
        db.Orders.FirstOrDefaultAsync(o => o.PublicToken == publicToken, ct);

    /// <summary>לפי האינדקס על CartId, עם הקופון (להחזרת השימוש כשההזמנה מוחלפת).</summary>
    public async Task<IReadOnlyList<Order>> GetPendingByCartAsync(int cartId, CancellationToken ct)
    {
        return await db.Orders
            .Include(o => o.Coupon)
            .Where(o => o.CartId == cartId && o.Status == OrderStatus.PendingPayment)
            .ToListAsync(ct);
    }

    /// <summary>Projection אחד לפי האינדקס הייחודי של PublicToken.</summary>
    public Task<OrderStatusRow?> GetStatusAsync(Guid publicToken, DateTime createdAfterUtc, CancellationToken ct)
    {
        return db.Orders
            .AsNoTracking()
            .Where(o => o.PublicToken == publicToken && o.CreatedAt >= createdAfterUtc)
            .Select(o => new OrderStatusRow(
                o.OrderNumber,
                o.Status,
                o.PaidAt,
                o.CreatedAt,
                o.Subtotal,
                o.Discount,
                o.CouponCode,
                o.DeliveryFee,
                o.Total,
                o.Installments,
                o.Email,
                o.Items
                    .OrderBy(i => i.Id)
                    .Select(i => new OrderStatusItemRow(i.NameSnapshot, i.OptionsSnapshot, i.Quantity, i.LineTotal))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>לפי האינדקס (Status, CreatedAt).</summary>
    public async Task<IReadOnlyList<Order>> GetPendingCreatedBeforeAsync(DateTime cutoffUtc, DateTime openedPaymentCutoffUtc,
        int take, CancellationToken ct)
    {
        return await db.Orders
            .Include(o => o.Coupon)
            .Where(o => o.Status == OrderStatus.PendingPayment
                        && (o.PaymentTransactionId == null ? o.CreatedAt < cutoffUtc : o.CreatedAt < openedPaymentCutoffUtc))
            .OrderBy(o => o.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
    }

    /// <summary>לפי האינדקס על UserId.</summary>
    public Task<bool> HasUserOrderInAsync(int userId, IReadOnlyCollection<OrderStatus> statuses, CancellationToken ct) =>
        db.Orders.AnyAsync(o => o.UserId == userId && statuses.Contains(o.Status), ct);

    /// <summary>התנגשות RowVersion = false, וה-ChangeTracker מתנקה כדי שהסבב הבא יטען נתונים טריים.</summary>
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
    }
}
