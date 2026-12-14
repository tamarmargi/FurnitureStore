using Store.DAL.Entities;

namespace Store.DAL.Seeding;

/// <summary>
/// מחולל פניות: שאלות על מוצרים, בקשות להצעת מחיר ופניות "צור קשר". פניות ישנות כבר טופלו ונסגרו,
/// והחדשות עדיין פתוחות. 3% מסומנות כספאם (F39).
/// </summary>
public static class LeadGenerator
{
    /// <summary>
    /// יוצר את הפניות לפי סדר התאריכים. שאלות מקושרות למוצרים לרכישה, ובקשות הצעת מחיר למוצרים בייצור אישי (כשיש כאלה).
    /// </summary>
    public static IEnumerable<Lead> Generate(Random random, IReadOnlyList<int> purchaseProductIds,
        IReadOnlyList<int> quoteProductIds, SeedOptions options)
    {
        var from = options.AnchorUtc.AddYears(-options.HistoryYears);
        var dates = Enumerable.Range(0, options.LeadCount)
            .Select(_ => random.NextDate(from, options.AnchorUtc))
            .Order()
            .ToList();

        foreach (var createdAt in dates)
        {
            yield return GenerateLead(random, purchaseProductIds, quoteProductIds, createdAt, options.AnchorUtc);
        }
    }

    /// <summary>פנייה אחת, עם סטטוס לפי הגיל שלה והיסטוריית הטיפול.</summary>
    private static Lead GenerateLead(Random random, IReadOnlyList<int> purchaseProductIds, IReadOnlyList<int> quoteProductIds,
        DateTime createdAt, DateTime anchorUtc)
    {
        var type = random.NextDouble() switch { < 0.5 => LeadType.Question, < 0.8 => LeadType.Quote, _ => LeadType.Contact };
        var isSpam = random.Chance(0.03);
        var lead = new Lead
        {
            Type = type,
            ProductId = type switch
            {
                LeadType.Quote when quoteProductIds.Count > 0 => random.Pick(quoteProductIds),
                LeadType.Contact => null,
                _ => random.Pick(purchaseProductIds),
            },
            Name = $"{random.Pick(SeedData.FirstNames)} {random.Pick(SeedData.LastNames)}",
            Phone = random.NextMobile(),
            Email = type == LeadType.Quote && random.Chance(0.5) ? null : $"lead{random.Next(1, 20_001)}@example.com",
            Message = isSpam
                ? "מבצע מיוחד! לחצו כאן http://spam.example"
                : random.Pick(type switch
                {
                    LeadType.Question => SeedData.QuestionMessages,
                    LeadType.Quote => SeedData.QuoteMessages,
                    _ => SeedData.ContactMessages,
                }),
            ConsentAt = createdAt,
            IsSpam = isSpam,
            Status = LeadStatus.New,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };

        var ageDays = (anchorUtc - createdAt).TotalDays;
        var target = isSpam ? LeadStatus.Closed : TargetStatus(random, ageDays);
        var at = createdAt;

        if (target is LeadStatus.InProgress or LeadStatus.Closed)
        {
            at = Cap(at.AddHours(random.Next(1, 49)), anchorUtc);
            AddChange(lead, LeadStatus.New, LeadStatus.InProgress, at);
        }

        if (target == LeadStatus.Closed)
        {
            at = Cap(at.AddDays(random.Next(1, 8)), anchorUtc);
            AddChange(lead, LeadStatus.InProgress, LeadStatus.Closed, at);
        }

        lead.Status = target;
        lead.UpdatedAt = at;
        return lead;
    }

    /// <summary>הסטטוס לפי גיל הפנייה: ישנות ברובן סגורות, חדשות ברובן פתוחות.</summary>
    private static LeadStatus TargetStatus(Random random, double ageDays)
    {
        var roll = random.NextDouble();
        return ageDays switch
        {
            > 30 => roll < 0.8 ? LeadStatus.Closed : roll < 0.9 ? LeadStatus.InProgress : LeadStatus.New,
            > 7 => roll < 0.5 ? LeadStatus.Closed : roll < 0.8 ? LeadStatus.InProgress : LeadStatus.New,
            _ => roll < 0.1 ? LeadStatus.Closed : roll < 0.4 ? LeadStatus.InProgress : LeadStatus.New,
        };
    }

    /// <summary>מוסיף שינוי סטטוס להיסטוריה של הפנייה.</summary>
    private static void AddChange(Lead lead, LeadStatus from, LeadStatus to, DateTime at) =>
        lead.StatusHistory.Add(new LeadStatusHistory { PreviousStatus = from, NewStatus = to, ChangedAt = at, ChangedBy = "seed:admin" });

    /// <summary>לא מאוחר מ"היום" של הנתונים.</summary>
    private static DateTime Cap(DateTime value, DateTime anchorUtc) => value <= anchorUtc ? value : anchorUtc;
}
