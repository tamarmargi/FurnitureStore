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
    /// <summary>העסקה עם המזהה הזה, עם ההזמנה שלה, אם כבר נרשמה (callback כפול), לעדכון. null אם לא.</summary>
    Task<PaymentTransaction?> FindTransactionAsync(string providerTransactionId, CancellationToken ct);

    /// <summary>ההזמנה לפי המספר שלה, עם השורות, לעדכון. null אם אין כזו.</summary>
    Task<Order?> FindOrderByNumberAsync(int orderNumber, CancellationToken ct);

    /// <summary>ההזמנה שנפתחה לה העסקה הזו בנדרים פלוס (D82), עם השורות, לעדכון. null אם אין כזו.</summary>
    Task<Order?> FindOrderByPaymentTransactionAsync(string paymentTransactionId, CancellationToken ct);

    /// <summary>ההזמנה לפי המספר שלה, לקריאה בלבד (להתאמה מול ההיסטוריה). null אם אין כזו.</summary>
    Task<OrderPaymentRow?> GetOrderPaymentRowAsync(int orderNumber, CancellationToken ct);

    /// <summary>עסקה שההתאמה רשמה להזמנה (MissingCallback) באותו סכום, לעדכון. null אם אין.</summary>
    Task<PaymentTransaction?> FindReconciledTransactionAsync(int orderId, decimal amount, CancellationToken ct);

    /// <summary>האם להזמנה כבר יש תשלום מאושר שהגיע ב-callback באותו סכום.</summary>
    Task<bool> HasCallbackPaymentAsync(int orderNumber, decimal amount, CancellationToken ct);

    /// <summary>ערך הגדרה מהמסד (SiteSettings), או null.</summary>
    Task<string?> GetSettingAsync(string key, CancellationToken ct);

    /// <summary>שומר ערך הגדרה מיד (יוצר או מעדכן).</summary>
    Task SaveSettingAsync(string key, string value, string updatedBy, CancellationToken ct);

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

/// <summary>מה שההתאמה מול ההיסטוריה צריכה לדעת על הזמנה: אם היא עוד ממתינה לתשלום, ומתי נוצרה.</summary>
public sealed record OrderPaymentRow(int OrderNumber, OrderStatus Status, DateTime CreatedAt);

/// <summary>מימוש מול AppDbContext.</summary>
public sealed class PaymentRepository(AppDbContext db) : IPaymentRepository
{
    /// <summary>לפי האינדקס הייחודי של ProviderTransactionId.</summary>
    public Task<PaymentTransaction?> FindTransactionAsync(string providerTransactionId, CancellationToken ct) =>
        db.PaymentTransactions.Include(p => p.Order).FirstOrDefaultAsync(p => p.ProviderTransactionId == providerTransactionId, ct);

    /// <summary>לפי האינדקס הייחודי על PaymentTransactionId.</summary>
    public Task<Order?> FindOrderByPaymentTransactionAsync(string paymentTransactionId, CancellationToken ct) =>
        db.Orders.Include(o => o.Items).Include(o => o.Coupon)
            .FirstOrDefaultAsync(o => o.PaymentTransactionId == paymentTransactionId, ct);

    /// <summary>הקרנה של שלושה שדות, בלי Tracking.</summary>
    public Task<OrderPaymentRow?> GetOrderPaymentRowAsync(int orderNumber, CancellationToken ct) =>
        db.Orders.AsNoTracking().Where(o => o.OrderNumber == orderNumber)
            .Select(o => new OrderPaymentRow(o.OrderNumber, o.Status, o.CreatedAt))
            .FirstOrDefaultAsync(ct);

    /// <summary>לפי האינדקס על OrderId.</summary>
    public Task<PaymentTransaction?> FindReconciledTransactionAsync(int orderId, decimal amount, CancellationToken ct) =>
        db.PaymentTransactions.FirstOrDefaultAsync(p => p.OrderId == orderId && p.Amount == amount
            && p.Source == PaymentSource.Reconciliation && p.AttentionReason == PaymentAttentionReason.MissingCallback, ct);

    /// <summary>שאילתת Any אחת.</summary>
    public Task<bool> HasCallbackPaymentAsync(int orderNumber, decimal amount, CancellationToken ct) =>
        db.PaymentTransactions.AnyAsync(p => p.Order!.OrderNumber == orderNumber && p.Amount == amount
            && p.Source == PaymentSource.Callback && p.Status == PaymentTransactionStatus.Approved, ct);

    /// <summary>לפי המפתח, בלי Tracking.</summary>
    public Task<string?> GetSettingAsync(string key, CancellationToken ct) =>
        db.SiteSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);

    /// <summary>טוען ומעדכן, או מוסיף; שמירה נפרדת מהטרנזקציה של התשלום.</summary>
    public async Task SaveSettingAsync(string key, string value, string updatedBy, CancellationToken ct)
    {
        var setting = await db.SiteSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            setting = new SiteSetting { Key = key };
            db.SiteSettings.Add(setting);
        }

        setting.Value = value;
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedBy = updatedBy;
        await db.SaveChangesAsync(ct);
    }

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
