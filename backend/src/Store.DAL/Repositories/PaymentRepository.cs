using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>
/// גישה לנתונים של callback התשלום (R5). כל הטעינות עם Tracking, וכל השינויים (עסקה, הזמנה, מלאי, סל, מיילים)
/// נשמרים ב-SaveChanges אחד, כלומר בטרנזקציה אחת.
/// </summary>
public interface IPaymentRepository
{
    /// <summary>העסקה עם המזהה הזה, אם כבר נרשמה (callback כפול), לעדכון. null אם לא.</summary>
    Task<PaymentTransaction?> FindTransactionAsync(string providerTransactionId, CancellationToken ct);

    /// <summary>ההזמנה לפי המספר שלה, עם השורות, לעדכון. null אם אין כזו.</summary>
    Task<Order?> FindOrderByNumberAsync(int orderNumber, CancellationToken ct);

    /// <summary>הווריאציות עם המוצר שלהן וכל הווריאציות של המוצר, לעדכון מלאי ולחישוב מחדש של שדות המוצר.</summary>
    Task<IReadOnlyList<ProductVariant>> GetVariantsForStockAsync(IReadOnlyCollection<int> variantIds, CancellationToken ct);

    /// <summary>הסל לפי המזהה, עם השורות, לעדכון. null אם נמחק.</summary>
    Task<Cart?> FindCartAsync(int cartId, CancellationToken ct);

    /// <summary>מוסיף את העסקה (נשמרת ב-TrySaveChangesAsync).</summary>
    void AddTransaction(PaymentTransaction transaction);

    /// <summary>מוסיף מייל לתור, באותה שמירה של התשלום (Outbox), כך שמייל לא נשלח על תשלום שלא נשמר.</summary>
    void QueueEmail(string to, string template, string payloadJson);

    /// <summary>
    /// שומר הכול בטרנזקציה אחת. false כשמשהו השתנה במקביל (RowVersion של הזמנה, וריאציה או סל), או כש-callback
    /// מקביל כבר רשם את אותה עסקה (אינדקס ייחודי); אז הנתונים שנטענו נזרקים, והקורא מתחיל מחדש.
    /// </summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct);
}

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class PaymentRepository(AppDbContext db) : IPaymentRepository
{
    /// <summary>לפי האינדקס הייחודי של ProviderTransactionId.</summary>
    public Task<PaymentTransaction?> FindTransactionAsync(string providerTransactionId, CancellationToken ct) =>
        db.PaymentTransactions.FirstOrDefaultAsync(p => p.ProviderTransactionId == providerTransactionId, ct);

    /// <summary>לפי האינדקס הייחודי של OrderNumber, עם השורות והקופון.</summary>
    public Task<Order?> FindOrderByNumberAsync(int orderNumber, CancellationToken ct) =>
        db.Orders.Include(o => o.Items).Include(o => o.Coupon).FirstOrDefaultAsync(o => o.OrderNumber == orderNumber, ct);

    /// <summary>שאילתה אחת לווריאציות, ושאילתה לכל הווריאציות של המוצרים שלהן (AsSplitQuery).</summary>
    public async Task<IReadOnlyList<ProductVariant>> GetVariantsForStockAsync(IReadOnlyCollection<int> variantIds,
        CancellationToken ct)
    {
        return await db.ProductVariants
            .AsSplitQuery()
            .Include(v => v.Product).ThenInclude(p => p.Variants)
            .Where(v => variantIds.Contains(v.Id))
            .ToListAsync(ct);
    }

    /// <summary>שאילתה אחת עם השורות.</summary>
    public Task<Cart?> FindCartAsync(int cartId, CancellationToken ct) =>
        db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == cartId, ct);

    /// <summary>מוסיף ל-ChangeTracker.</summary>
    public void AddTransaction(PaymentTransaction transaction) => db.PaymentTransactions.Add(transaction);

    /// <summary>הודעה ממתינה לשליחה מיד, כמו ב-EmailOutboxRepository.</summary>
    public void QueueEmail(string to, string template, string payloadJson)
    {
        var now = DateTime.UtcNow;
        db.EmailOutbox.Add(new EmailOutboxMessage
        {
            To = to,
            Template = template,
            PayloadJson = payloadJson,
            Status = EmailStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
        });
    }

    /// <summary>
    /// התנגשות RowVersion, או הפרת אינדקס ייחודי (2601/2627) = false, וה-ChangeTracker מתנקה. פרטי SQL Server נשארים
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
}
