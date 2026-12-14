using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>גישה להזמנות לצד הלקוח ולמשימות הרקע: יצירה, וביטול הזמנות שלא שולמו.</summary>
public interface IOrderRepository
{
    /// <summary>מוסיף הזמנה חדשה (נשמרת ב-SaveChangesAsync, ומקבלת מספר הזמנה מה-Sequence).</summary>
    void Add(Order order);

    /// <summary>שומר את השינויים.</summary>
    Task SaveChangesAsync(CancellationToken ct);

    /// <summary>ההזמנות שממתינות לתשלום ונוצרו מהסל הזה, לעדכון (כדי לבטל אותן כשנוצרת הזמנה חדשה מאותו סל).</summary>
    Task<IReadOnlyList<Order>> GetPendingByCartAsync(int cartId, CancellationToken ct);

    /// <summary>עד take הזמנות שממתינות לתשלום ונוצרו לפני cutoffUtc, הישנות קודם, לעדכון.</summary>
    Task<IReadOnlyList<Order>> GetPendingCreatedBeforeAsync(DateTime cutoffUtc, int take, CancellationToken ct);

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

    /// <summary>לפי האינדקס על CartId.</summary>
    public async Task<IReadOnlyList<Order>> GetPendingByCartAsync(int cartId, CancellationToken ct)
    {
        return await db.Orders
            .Where(o => o.CartId == cartId && o.Status == OrderStatus.PendingPayment)
            .ToListAsync(ct);
    }

    /// <summary>לפי האינדקס (Status, CreatedAt).</summary>
    public async Task<IReadOnlyList<Order>> GetPendingCreatedBeforeAsync(DateTime cutoffUtc, int take, CancellationToken ct)
    {
        return await db.Orders
            .Where(o => o.Status == OrderStatus.PendingPayment && o.CreatedAt < cutoffUtc)
            .OrderBy(o => o.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
    }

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
