using System.Collections.Concurrent;
using Store.DAL.External.Nedarim;

namespace Store.Tests.Integration;

/// <summary>
/// נדרים פלוס מדומה לבדיקות: פותחת עסקאות (ושומרת את הבקשה כדי שהבדיקה תוכל לבדוק אותה), ומחזירה היסטוריית עסקאות
/// שהבדיקה הוסיפה. Available = false מדמה נדרים פלוס שלא זמינה.
/// </summary>
public sealed class FakeNedarimClient : INedarimClient
{
    private readonly ConcurrentDictionary<string, NedarimCreateRequest> _created = new();
    private readonly ConcurrentDictionary<long, NedarimHistoryRow> _history = new();
    private int _next;

    /// <summary>האם נדרים פלוס זמינה. כשלא, פתיחת עסקה מחזירה Failed וההיסטוריה null.</summary>
    public bool Available { get; set; } = true;

    /// <summary>תמיד יש פרטי חיבור.</summary>
    public bool CanCreateTransactions => true;

    /// <summary>תמיד יש מפתח API.</summary>
    public bool CanReadHistory => true;

    /// <summary>הבקשה שפתחה את העסקה הזו.</summary>
    public NedarimCreateRequest RequestFor(string transactionId) => _created[transactionId];

    /// <summary>כמה עסקאות נפתחו עד עכשיו.</summary>
    public int CreatedCount => _created.Count;

    /// <summary>מוסיף עסקה להיסטוריה, כאילו חויבה בנדרים פלוס.</summary>
    public void AddHistory(NedarimHistoryRow row) => _history[row.TransactionId] = row;

    /// <summary>מזהה ומפתח חדשים, ושומר את הבקשה; Failed כשלא זמינה.</summary>
    public Task<NedarimCreateResult> CreateTransactionAsync(NedarimCreateRequest request, CancellationToken ct)
    {
        if (!Available)
        {
            return Task.FromResult<NedarimCreateResult>(new NedarimCreateResult.Failed("unavailable"));
        }

        var id = $"C{Interlocked.Increment(ref _next)}-{Guid.NewGuid():N}"[..20];
        _created[id] = request;
        return Task.FromResult<NedarimCreateResult>(new NedarimCreateResult.Created(id, $"K{Guid.NewGuid():N}"[..8]));
    }

    /// <summary>העסקאות אחרי afterId, לפי הסדר, עד max; null כשלא זמינה.</summary>
    public Task<IReadOnlyList<NedarimHistoryRow>?> GetHistoryAsync(long? afterId, int max, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<NedarimHistoryRow>?>(Available
            ? _history.Values.Where(r => afterId is null || r.TransactionId > afterId).OrderBy(r => r.TransactionId).Take(max).ToList()
            : null);
}
