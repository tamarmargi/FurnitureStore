using System.Collections.Concurrent;
using Store.DAL.External.Nedarim;

namespace Store.Tests.Integration;

/// <summary>
/// נדרים פלוס מדומה לבדיקות: עסקה "קיימת" רק אחרי שהבדיקה הוסיפה אותה. עסקה שלא נוספה לא מאומתת, בדיוק כמו
/// במימוש האמיתי בלי פרטי חיבור.
/// </summary>
public sealed class FakeNedarimClient : INedarimClient
{
    private readonly ConcurrentDictionary<string, NedarimTransaction> _transactions = new();

    /// <summary>רושם עסקה, כאילו בוצעה בנדרים פלוס.</summary>
    public void Add(NedarimTransaction transaction) => _transactions[transaction.TransactionId] = transaction;

    /// <summary>העסקה אם נרשמה, אחרת null.</summary>
    public Task<NedarimTransaction?> GetTransactionAsync(string transactionId, CancellationToken ct) =>
        Task.FromResult(_transactions.GetValueOrDefault(transactionId));
}
