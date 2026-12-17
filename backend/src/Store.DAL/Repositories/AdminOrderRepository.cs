using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>שורה ברשימת ההזמנות בניהול.</summary>
public sealed record AdminOrderListRow(
    int Id,
    int OrderNumber,
    DateTime CreatedAt,
    string FirstName,
    string LastName,
    string Phone,
    string City,
    decimal Total,
    OrderStatus Status,
    DateTime? PaidAt,
    int Installments,
    DateOnly? DeliveryDate,
    string? DeliveryWindow,
    bool HasInternalNotes,
    bool NeedsAttention,
    byte[] RowVersion);

/// <summary>כל פרטי ההזמנה למסך ההזמנה בניהול.</summary>
public sealed record AdminOrderDetailsRow(
    int Id,
    int OrderNumber,
    OrderStatus Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? PaidAt,
    DateTime? CancelledAt,
    decimal? RefundedAmount,
    decimal? CancellationFee,
    DateTime? RefundedAt,
    string FirstName,
    string LastName,
    string Phone,
    string Email,
    string City,
    string Street,
    string? Floor,
    bool HasElevator,
    string? DeliveryNotes,
    decimal Subtotal,
    decimal Discount,
    decimal DeliveryFee,
    decimal Total,
    int Installments,
    string? CouponCode,
    DateOnly? DeliveryDate,
    string? DeliveryWindow,
    string? InternalNotes,
    byte[] RowVersion,
    IReadOnlyList<AdminOrderItemRow> Items,
    IReadOnlyList<AdminPaymentRow> Payments);

/// <summary>שורת הזמנה במסך ההזמנה בניהול.</summary>
public sealed record AdminOrderItemRow(
    int? ProductId,
    string Name,
    string Sku,
    string OptionsSnapshot,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

/// <summary>עסקה מנדרים פלוס (F34), במסך ההזמנה וברשימת התשלומים לטיפול. OrderId = null כשאין לה הזמנה.</summary>
public sealed record AdminPaymentRow(
    int Id,
    int? OrderId,
    int? OrderNumber,
    string ProviderTransactionId,
    decimal Amount,
    int Installments,
    string? ApprovalNumber,
    PaymentTransactionStatus Status,
    PaymentSource Source,
    PaymentAttentionReason AttentionReason,
    DateTime ReceivedAt,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    string? ResolutionNote,
    byte[] RowVersion);

/// <summary>רשומה בהיסטוריית הסטטוסים של הזמנה (R7).</summary>
public sealed record OrderHistoryRow(
    OrderStatus? PreviousStatus,
    OrderStatus NewStatus,
    DateTime ChangedAt,
    string ChangedBy,
    string? Note);

/// <summary>גישה להזמנות לממשק הניהול: רשימה, פרטים, היסטוריה ועדכון סטטוס.</summary>
public interface IAdminOrderRepository
{
    /// <summary>עמוד אחד של הזמנות לפי הסינון, עם הספירה הכוללת. הכול במסד.</summary>
    Task<Page<AdminOrderListRow>> QueryAsync(AdminOrderFilter filter, CancellationToken ct);

    /// <summary>פרטי ההזמנה לקריאה בלבד, או null אם אין כזו.</summary>
    Task<AdminOrderDetailsRow?> GetDetailsAsync(int id, CancellationToken ct);

    /// <summary>היסטוריית הסטטוסים מהישנה לחדשה, או null אם ההזמנה לא קיימת.</summary>
    Task<IReadOnlyList<OrderHistoryRow>?> GetHistoryAsync(int id, CancellationToken ct);

    /// <summary>ההזמנה עם השורות והקופון (להחזרת שימוש בביטול לפני תשלום), לעדכון. null אם אין כזו.</summary>
    Task<Order?> FindForUpdateAsync(int id, CancellationToken ct);

    /// <summary>הווריאציות עם המוצר וכל הווריאציות שלו, לעדכון המלאי והשדות המחושבים של המוצר.</summary>
    Task<IReadOnlyList<ProductVariant>> GetVariantsForStockAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct);

    /// <summary>
    /// שומר הכול בטרנזקציה אחת. false כשההזמנה או וריאציה השתנו במקביל (RowVersion); אז השינויים נזרקים.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);

    /// <summary>שוכח את כל מה שנטען, כדי שהעדכון הבא (למשל הפריט הבא ב-Bulk) יתחיל מנתונים טריים.</summary>
    void ClearTracking();
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class AdminOrderRepository(AppDbContext db) : IAdminOrderRepository
{
    /// <summary>
    /// סינון לפי האינדקסים (Status, CreatedAt), (Phone), (FirstName), (LastName); Projection לשורה; מיון יציב לפי Id
    /// בסוף; ורק אז ספירה ועמוד אחד.
    /// </summary>
    public Task<Page<AdminOrderListRow>> QueryAsync(AdminOrderFilter filter, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking();

        if (filter.Statuses.Count > 0)
        {
            // הסטטוסים כקבועים בשאילתה ולא כפרמטר JSON: כך SQL Server יודע אילו ערכים, ובוחר Seek על (Status, CreatedAt)
            // במקום סריקה (T-52: ברשימת "לטיפול" 5,231 → 514 קריאות). יש מעט צירופים של סטטוסים, ולכן מעט תוכניות ב-Cache.
            var statuses = filter.Statuses.Distinct().Order().ToList();
            query = query.Where(o => EF.Constant(statuses).Contains(o.Status));
        }

        if (filter.CreatedFromUtc is { } from)
        {
            query = query.Where(o => o.CreatedAt >= from);
        }

        if (filter.CreatedBeforeUtc is { } before)
        {
            query = query.Where(o => o.CreatedAt < before);
        }

        if (!string.IsNullOrEmpty(filter.Digits))
        {
            var digits = filter.Digits;
            int? orderNumber = digits.Length <= 9 ? int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture) : null;
            query = query.Where(o => o.OrderNumber == orderNumber || o.Phone.StartsWith(digits));
        }

        foreach (var term in filter.NameTerms)
        {
            query = query.Where(o => o.FirstName.StartsWith(term) || o.LastName.StartsWith(term));
        }

        var sorted = (filter.Sort, filter.Descending) switch
        {
            (AdminOrderSort.OrderNumber, false) => query.OrderBy(o => o.OrderNumber),
            (AdminOrderSort.OrderNumber, true) => query.OrderByDescending(o => o.OrderNumber),
            (AdminOrderSort.Total, false) => query.OrderBy(o => o.Total).ThenByDescending(o => o.Id),
            (AdminOrderSort.Total, true) => query.OrderByDescending(o => o.Total).ThenByDescending(o => o.Id),
            (AdminOrderSort.DeliveryDate, false) => query.OrderBy(o => o.DeliveryDate == null)
                .ThenBy(o => o.DeliveryDate).ThenBy(o => o.Id),
            (AdminOrderSort.DeliveryDate, true) => query.OrderBy(o => o.DeliveryDate == null)
                .ThenByDescending(o => o.DeliveryDate).ThenByDescending(o => o.Id),
            (_, false) => query.OrderBy(o => o.CreatedAt).ThenBy(o => o.Id),
            _ => query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id),
        };

        return sorted
            .Select(o => new AdminOrderListRow(
                o.Id,
                o.OrderNumber,
                o.CreatedAt,
                o.FirstName,
                o.LastName,
                o.Phone,
                o.City,
                o.Total,
                o.Status,
                o.PaidAt,
                o.Installments,
                o.DeliveryDate,
                o.DeliveryWindow,
                o.InternalNotes != null,
                o.Payments.Any(p => p.AttentionReason != PaymentAttentionReason.None && p.ResolvedAt == null),
                o.RowVersion))
            .ToPageAsync(filter.Skip, filter.Take, ct);
    }

    /// <summary>Projection אחד עם השורות והעסקאות (Split Query, כדי שלא יוכפלו השורות).</summary>
    public Task<AdminOrderDetailsRow?> GetDetailsAsync(int id, CancellationToken ct)
    {
        return db.Orders
            .AsNoTracking()
            .AsSplitQuery()
            .Where(o => o.Id == id)
            .Select(o => new AdminOrderDetailsRow(
                o.Id,
                o.OrderNumber,
                o.Status,
                o.CreatedAt,
                o.UpdatedAt,
                o.PaidAt,
                o.CancelledAt,
                o.RefundedAmount,
                o.CancellationFee,
                o.RefundedAt,
                o.FirstName,
                o.LastName,
                o.Phone,
                o.Email,
                o.City,
                o.Street,
                o.Floor,
                o.HasElevator,
                o.DeliveryNotes,
                o.Subtotal,
                o.Discount,
                o.DeliveryFee,
                o.Total,
                o.Installments,
                o.CouponCode,
                o.DeliveryDate,
                o.DeliveryWindow,
                o.InternalNotes,
                o.RowVersion,
                o.Items
                    .OrderBy(i => i.Id)
                    .Select(i => new AdminOrderItemRow(
                        i.ProductId, i.NameSnapshot, i.SkuSnapshot, i.OptionsSnapshot, i.UnitPrice, i.Quantity, i.LineTotal))
                    .ToList(),
                o.Payments
                    .OrderBy(p => p.ReceivedAt)
                    .Select(p => new AdminPaymentRow(
                        p.Id, p.OrderId, o.OrderNumber, p.ProviderTransactionId, p.Amount, p.Installments,
                        p.ApprovalNumber, p.Status, p.Source, p.AttentionReason, p.ReceivedAt, p.ResolvedAt,
                        p.ResolvedBy, p.ResolutionNote, p.RowVersion))
                    .ToList()))
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>לפי האינדקס (OrderId, ChangedAt). שאילתה נפרדת לבדיקה שההזמנה קיימת, כדי להבדיל בין 404 לרשימה ריקה.</summary>
    public async Task<IReadOnlyList<OrderHistoryRow>?> GetHistoryAsync(int id, CancellationToken ct)
    {
        if (!await db.Orders.AnyAsync(o => o.Id == id, ct))
        {
            return null;
        }

        return await db.OrderStatusHistory
            .AsNoTracking()
            .Where(h => h.OrderId == id)
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new OrderHistoryRow(h.PreviousStatus, h.NewStatus, h.ChangedAt, h.ChangedBy, h.Note))
            .ToListAsync(ct);
    }

    /// <summary>שאילתה אחת עם השורות והקופון.</summary>
    public Task<Order?> FindForUpdateAsync(int id, CancellationToken ct) =>
        db.Orders.Include(o => o.Items).Include(o => o.Coupon).FirstOrDefaultAsync(o => o.Id == id, ct);

    /// <summary>Split Query: הווריאציות, ולכל אחת המוצר עם כל הווריאציות שלו.</summary>
    public async Task<IReadOnlyList<ProductVariant>> GetVariantsForStockAsync(IReadOnlyCollection<int> variantIds,
        CancellationToken ct)
    {
        return await db.ProductVariants
            .AsSplitQuery()
            .Include(v => v.Product).ThenInclude(p => p.Variants)
            .Where(v => variantIds.Contains(v.Id))
            .ToListAsync(ct);
    }

    /// <summary>התנגשות RowVersion = false, וה-ChangeTracker מתנקה כדי שהניסיון הבא יטען נתונים טריים.</summary>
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

    /// <summary>מנקה את ה-ChangeTracker.</summary>
    public void ClearTracking() => db.ChangeTracker.Clear();
}
