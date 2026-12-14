using Store.DAL.Entities;
using Store.DAL.Seeding;

namespace Store.Tests.Seeding;

/// <summary>בדיקות מחולל ההזמנות: סכומים נכונים, מסלול סטטוסים חוקי, תשלום להזמנה ששולמה, ושום דבר אחרי "היום".</summary>
public sealed class OrderGeneratorTests
{
    private static readonly SeedOptions Options = new() { OrderCount = 3_000 };

    private static readonly SeedVariant[] Variants =
    [
        new(1, 11, "ספה דגם ונציה", "LS-0001-01", 3990, 250, """{"צבע":"אפור"}""", TracksStock: true),
        new(2, 21, "מזרן דגם אוסלו", "MT-0002-01", 1490, 100, """{"מידת מזרן":"90/190"}""", TracksStock: true),
        new(3, 31, "ארון דגם פריז", "CL-0003-01", 6290, 350, """{"צבע":"לבן"}""", TracksStock: false),
    ];

    /// <summary>ההזמנות שנוצרות עם Seed קבוע.</summary>
    private static List<Order> Orders(int seed = 5) => OrderGenerator.Generate(new Random(seed), Variants, Options).ToList();

    /// <summary>הסכומים מחושבים מהשורות: סה"כ = מוצרים + הובלה, והובלה = מחיר ההובלה × כמות.</summary>
    [Fact]
    public void Totals_MatchLines()
    {
        Assert.All(Orders(), o =>
        {
            Assert.Equal(o.Items.Sum(i => i.UnitPrice * i.Quantity), o.Subtotal);
            Assert.Equal(o.Items.Sum(i => i.UnitDeliveryFee * i.Quantity), o.DeliveryFee);
            Assert.Equal(o.Subtotal + o.DeliveryFee, o.Total);
            Assert.InRange(o.Installments, 1, 12);
            Assert.Equal(o.Items.Count, o.Items.Select(i => i.VariantId).Distinct().Count());
        });
    }

    /// <summary>
    /// ההיסטוריה מתחילה ב"ממתין לתשלום", עולה בזמן, לא עוברת את "היום", ונגמרת בסטטוס של ההזמנה.
    /// להזמנה ששולמה יש עסקה אחת בסכום ההזמנה.
    /// </summary>
    [Fact]
    public void StatusHistory_IsValidPath()
    {
        Assert.All(Orders(), o =>
        {
            Assert.Equal(OrderStatus.PendingPayment, o.StatusHistory[0].NewStatus);
            Assert.Equal(o.Status, o.StatusHistory[^1].NewStatus);
            Assert.True(o.StatusHistory.Zip(o.StatusHistory.Skip(1)).All(p => p.First.ChangedAt <= p.Second.ChangedAt));
            Assert.True(o.StatusHistory.Zip(o.StatusHistory.Skip(1)).All(p => p.Second.PreviousStatus == p.First.NewStatus));
            Assert.All(o.StatusHistory, h => Assert.True(h.ChangedAt <= Options.AnchorUtc));

            if (o.PaidAt is null)
            {
                Assert.Empty(o.Payments);
            }
            else
            {
                Assert.Equal(o.Total, Assert.Single(o.Payments).Amount);
            }
        });
    }

    /// <summary>המעברים המותרים לפי טבלת הסטטוסים בתוכנית העבודה. יוחלף בטבלה מה-Domain כשתיבנה (T-44).</summary>
    private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
    {
        [OrderStatus.PendingPayment] = [OrderStatus.Paid, OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.InProduction, OrderStatus.ReadyForDelivery, OrderStatus.Cancelled],
        [OrderStatus.InProduction] = [OrderStatus.ReadyForDelivery, OrderStatus.Cancelled],
        [OrderStatus.ReadyForDelivery] = [OrderStatus.DeliveryScheduled, OrderStatus.Cancelled],
        [OrderStatus.DeliveryScheduled] = [OrderStatus.Delivered, OrderStatus.ReadyForDelivery],
        [OrderStatus.Delivered] = [OrderStatus.Returned],
    };

    /// <summary>
    /// כל מעבר בהיסטוריה מותר לפי הטבלה, ו"שולמה" ישר ל"מוכנה להובלה" רק כשכל השורות מוריאציות עם מלאי במחסן.
    /// </summary>
    [Fact]
    public void StatusHistory_UsesOnlyAllowedTransitions()
    {
        var fromStock = Variants.Where(v => v.TracksStock).Select(v => (int?)v.VariantId).ToHashSet();

        Assert.All(Orders(), o =>
        {
            foreach (var change in o.StatusHistory.Skip(1))
            {
                Assert.Contains(change.NewStatus, AllowedTransitions[change.PreviousStatus!.Value]);
                if (change is { PreviousStatus: OrderStatus.Paid, NewStatus: OrderStatus.ReadyForDelivery })
                {
                    Assert.All(o.Items, i => Assert.Contains(i.VariantId, fromStock));
                }
            }
        });
    }

    /// <summary>ההזמנות מגיעות בכל הסטטוסים, כך שמסכי הניהול והמדידות רואים תמונה אמיתית.</summary>
    [Fact]
    public void Orders_CoverAllMainStatuses()
    {
        var statuses = Orders().Select(o => o.Status).ToHashSet();

        Assert.Contains(OrderStatus.Delivered, statuses);
        Assert.Contains(OrderStatus.Cancelled, statuses);
        Assert.Contains(OrderStatus.InProduction, statuses);
        Assert.Contains(OrderStatus.Returned, statuses);
    }

    /// <summary>אותו Seed יוצר אותן הזמנות.</summary>
    [Fact]
    public void SameSeed_SameOrders()
    {
        static string Fingerprint(List<Order> orders) =>
            string.Join("|", orders.Select(o => $"{o.CreatedAt:O}:{o.Total}:{o.Status}:{o.Phone}:{o.PublicToken}"));

        Assert.Equal(Fingerprint(Orders(9)), Fingerprint(Orders(9)));
    }
}
