namespace Store.DAL.Seeding;

/// <summary>כמה נתונים ליצור, ומאיזה Seed. ברירת המחדל לפי תוכנית העבודה (T-03).</summary>
public sealed record SeedOptions
{
    /// <summary>כמות קטנה לפיתוח יומיומי: נוצרת תוך שניות (הפקודה --seed).</summary>
    public static SeedOptions Development => new() { ProductCount = 300, OrderCount = 2_000, LeadCount = 500 };

    /// <summary>הכמות המלאה לפי התוכנית, למדידת ביצועים (הפקודה --seed-full).</summary>
    public static SeedOptions Full => new();

    public int ProductCount { get; init; } = 2_000;
    public int OrderCount { get; init; } = 100_000;
    public int LeadCount { get; init; } = 20_000;

    /// <summary>אותו Seed יוצר בדיוק אותם נתונים בכל הרצה.</summary>
    public int RandomSeed { get; init; } = 20261214;

    /// <summary>
    /// "היום" של הנתונים: כל התאריכים מחושבים אחורה ממנו, ולא מהשעון, כדי שהתוצאה תהיה זהה בכל הרצה.
    /// </summary>
    public DateTime AnchorUtc { get; init; } = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    /// <summary>כמה שנים אחורה מתפזרות ההזמנות והפניות.</summary>
    public int HistoryYears { get; init; } = 3;
}

/// <summary>פעולות עזר על Random, כדי שהמחוללים יישארו קריאים.</summary>
internal static class RandomExtensions
{
    /// <summary>ערך אקראי מתוך רשימה.</summary>
    public static T Pick<T>(this Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];

    /// <summary>true בהסתברות הנתונה (0 עד 1).</summary>
    public static bool Chance(this Random random, double probability) => random.NextDouble() < probability;

    /// <summary>כמה ערכים שונים מתוך רשימה, בסדר המקורי שלהם.</summary>
    public static List<T> PickDistinct<T>(this Random random, IReadOnlyList<T> items, int count) =>
        items.Select((item, index) => (item, key: random.Next()))
            .OrderBy(x => x.key)
            .Take(Math.Min(count, items.Count))
            .Select(x => x.item)
            .OrderBy(items.IndexOf)
            .ToList();

    /// <summary>GUID שנוצר מה-Random, כך שגם הוא זהה בין הרצות.</summary>
    public static Guid NextGuid(this Random random)
    {
        Span<byte> bytes = stackalloc byte[16];
        random.NextBytes(bytes);
        return new Guid(bytes);
    }

    /// <summary>מחיר עגול שמסתיים ב-90 (למשל 3,290), בטווח הנתון.</summary>
    public static decimal NextPrice(this Random random, int min, int max) =>
        Math.Max(min, random.Next(min, max + 1) / 100 * 100 - 10);

    /// <summary>טלפון נייד ישראלי אקראי, ספרות בלבד.</summary>
    public static string NextMobile(this Random random) =>
        $"05{random.Pick(MobilePrefixes)}{random.Next(0, 10_000_000):D7}";

    private static readonly int[] MobilePrefixes = [0, 2, 3, 4, 5, 8];

    /// <summary>מועד אקראי בין שני תאריכים.</summary>
    public static DateTime NextDate(this Random random, DateTime from, DateTime to) =>
        from.AddSeconds(random.NextDouble() * (to - from).TotalSeconds);
}

/// <summary>IndexOf על IReadOnlyList, ל-PickDistinct.</summary>
internal static class ReadOnlyListExtensions
{
    /// <summary>המיקום של הפריט ברשימה, או 1- אם אינו בה.</summary>
    public static int IndexOf<T>(this IReadOnlyList<T> items, T item)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}
