namespace Store.BL.Services.Account;

/// <summary>
/// סופר ניסיונות התחברות לפי מייל (מנורמל), בלי קשר לשאלה אם יש חשבון כזה (D43): אחרי 3 ניסיונות בלי הצלחה נדרשת בדיקת
/// בוטים. מונה בזיכרון השרת (שרת אחד, D8), שנמחק 15 דקות אחרי הניסיון האחרון או בהתחברות מוצלחת.
/// </summary>
public interface ILoginAttemptTracker
{
    /// <summary>
    /// רושם ניסיון חדש ומחזיר את מספרו, באופן אטומי: בקשות במקביל מקבלות מספרים שונים, ולכן אף אחת לא "מקדימה" את הסף.
    /// </summary>
    int Register(string normalizedEmail);

    /// <summary>מאפס את המונה אחרי התחברות מוצלחת.</summary>
    void Reset(string normalizedEmail);
}

/// <summary>מימוש עם מילון ונעילה. רשומות שפג תוקפן נמחקות מדי פעם, כדי שהמילון לא יגדל בלי סוף.</summary>
public sealed class LoginAttemptTracker(TimeProvider clock) : ILoginAttemptTracker
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private const int PruneAbove = 10_000;

    private readonly Dictionary<string, (int Count, DateTimeOffset LastAt)> _attempts = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    /// <summary>מונה שעבר עליו חלון של 15 דקות בלי ניסיון מתחיל מחדש.</summary>
    public int Register(string normalizedEmail)
    {
        var now = clock.GetUtcNow();
        lock (_lock)
        {
            if (_attempts.Count > PruneAbove)
            {
                foreach (var expired in _attempts.Where(a => now - a.Value.LastAt > Window).Select(a => a.Key).ToList())
                {
                    _attempts.Remove(expired);
                }
            }

            var count = _attempts.TryGetValue(normalizedEmail, out var entry) && now - entry.LastAt <= Window ? entry.Count + 1 : 1;
            _attempts[normalizedEmail] = (count, now);
            return count;
        }
    }

    /// <summary>מוחק את הרשומה.</summary>
    public void Reset(string normalizedEmail)
    {
        lock (_lock)
        {
            _attempts.Remove(normalizedEmail);
        }
    }
}
