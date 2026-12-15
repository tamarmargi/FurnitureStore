using System.Text.Json;
using Store.DAL.Entities;

namespace Store.DAL.Seeding;

/// <summary>
/// וריאציה שאפשר להזמין, עם המחיר בפועל והאפשרויות שלה, כבסיס לשורות הזמנה.
/// TracksStock = יש לה מלאי במחסן (לא ייצור לפי הזמנה), ולכן הזמנה שלה יכולה לעבור ישר ל"מוכנה להובלה".
/// </summary>
public sealed record SeedVariant(int ProductId, int VariantId, string ProductName, string Sku,
    decimal UnitPrice, decimal DeliveryFee, string OptionsJson, bool TracksStock);

/// <summary>
/// מחולל הזמנות היסטוריות. כל הזמנה עוברת את מסלול הסטטוסים האמיתי (ממתין לתשלום → שולמה → ... → נמסרה),
/// עם זמנים עולים, והמסלול נחתך ב"היום" של הנתונים. כך הזמנות ישנות נמסרו, והחדשות נמצאות באמצע התהליך.
/// </summary>
public static class OrderGenerator
{
    private const string Admin = "seed:admin";
    private const string Callback = "system:nedarim-callback";

    /// <summary>יוצר את ההזמנות לפי סדר התאריכים, כך שמספרי ההזמנה עולים יחד עם הזמן.</summary>
    public static IEnumerable<Order> Generate(Random random, IReadOnlyList<SeedVariant> variants, SeedOptions options)
    {
        var from = options.AnchorUtc.AddYears(-options.HistoryYears);
        var dates = Enumerable.Range(0, options.OrderCount)
            .Select(_ => random.NextDate(from, options.AnchorUtc))
            .Order()
            .ToList();

        foreach (var createdAt in dates)
        {
            yield return GenerateOrder(random, variants, createdAt, options.AnchorUtc);
        }
    }

    /// <summary>הזמנה אחת: לקוח, שורות, סכומים, מסלול סטטוסים ותשלום.</summary>
    private static Order GenerateOrder(Random random, IReadOnlyList<SeedVariant> variants, DateTime createdAt, DateTime anchorUtc)
    {
        var customer = random.Next(1, 30_001);
        var floor = random.Next(0, 13);
        var order = new Order
        {
            PublicToken = random.NextGuid(),
            PaymentNonce = random.NextGuid(),
            FirstName = random.Pick(SeedData.FirstNames),
            LastName = random.Pick(SeedData.LastNames),
            Phone = random.NextMobile(),
            Email = $"customer{customer}@example.com",
            City = random.Pick(SeedData.Cities),
            Street = $"{random.Pick(SeedData.Streets)} {random.Next(1, 120)}",
            Floor = floor == 0 ? "קרקע" : floor.ToString(),
            HasElevator = floor > 2 && random.Chance(0.8),
            DeliveryNotes = random.Chance(0.2) ? random.Pick(SeedData.DeliveryNotes) : null,
            TermsAcceptedAt = createdAt,
            Installments = random.Chance(0.4) ? 1 : random.Next(2, 13),
            CreatedAt = createdAt,
        };

        var allFromStock = AddItems(random, variants, order);
        var plannedDelivery = AddStatusPath(random, order, createdAt, anchorUtc, allFromStock);

        if (order.Status is OrderStatus.DeliveryScheduled or OrderStatus.Delivered or OrderStatus.Returned)
        {
            order.DeliveryDate = DateOnly.FromDateTime(plannedDelivery);
            order.DeliveryWindow = random.Pick(SeedData.DeliveryWindows);
        }

        if (order.PaidAt is { } paidAt)
        {
            order.Payments.Add(new PaymentTransaction
            {
                ProviderTransactionId = $"SEED-{random.NextGuid():N}",
                Amount = order.Total,
                Installments = order.Installments,
                ApprovalNumber = random.Next(1_000_000, 10_000_000).ToString(),
                Status = PaymentTransactionStatus.Approved,
                Source = PaymentSource.Callback,
                ReceivedAt = paidAt,
                VerifiedAt = paidAt,
            });
        }

        return order;
    }

    /// <summary>
    /// 1–3 שורות שונות, כמות 1 או 2. הסכומים מחושבים מהשורות: מוצרים, והובלה לפי מחיר ההובלה של כל יחידה.
    /// מחזיר true אם כל השורות מהמלאי במחסן.
    /// </summary>
    private static bool AddItems(Random random, IReadOnlyList<SeedVariant> variants, Order order)
    {
        var lineCount = Math.Min(variants.Count, random.NextDouble() switch { < 0.6 => 1, < 0.9 => 2, _ => 3 });
        var picked = new HashSet<int>();
        while (picked.Count < lineCount)
        {
            picked.Add(random.Next(variants.Count));
        }

        foreach (var variant in picked.Select(i => variants[i]))
        {
            var quantity = random.Chance(0.15) ? 2 : 1;
            order.Items.Add(new OrderItem
            {
                ProductId = variant.ProductId,
                VariantId = variant.VariantId,
                NameSnapshot = variant.ProductName,
                SkuSnapshot = variant.Sku,
                OptionsSnapshot = variant.OptionsJson,
                UnitPrice = variant.UnitPrice,
                UnitDeliveryFee = variant.DeliveryFee,
                Quantity = quantity,
                LineTotal = variant.UnitPrice * quantity,
                StockTaken = variant.TracksStock ? quantity : 0,
            });
        }

        order.Subtotal = order.Items.Sum(i => i.LineTotal);
        order.DeliveryFee = order.Items.Sum(i => i.UnitDeliveryFee * i.Quantity);
        order.Total = order.Subtotal + order.DeliveryFee;
        return picked.All(i => variants[i].TracksStock);
    }

    /// <summary>
    /// בונה את המסלול המתוכנן של ההזמנה עם זמנים, חותך אותו ב"היום", וכותב סטטוס והיסטוריה.
    /// 3% לא שולמו ובוטלו אחרי 24 שעות, 4% בוטלו אחרי תשלום, 2% הוחזרו אחרי מסירה. מחזיר את מועד המסירה המתוכנן.
    /// כל מעבר מותר לפי טבלת הסטטוסים בתוכנית: "שולמה" ישר ל"מוכנה" רק כשהכול מהמלאי, וביטול רק לפני תיאום הובלה.
    /// </summary>
    private static DateTime AddStatusPath(Random random, Order order, DateTime createdAt, DateTime anchorUtc, bool allFromStock)
    {
        var path = new List<(OrderStatus Status, DateTime At, string By, string? Note)>
        {
            (OrderStatus.PendingPayment, createdAt, "system:checkout", null),
        };
        var plannedDelivery = createdAt;

        if (random.Chance(0.03))
        {
            path.Add((OrderStatus.Cancelled, createdAt.AddHours(24), "system:payment-timeout", "לא התקבל תשלום תוך 24 שעות"));
        }
        else
        {
            var at = createdAt.AddMinutes(random.Next(1, 10));
            path.Add((OrderStatus.Paid, at, Callback, null));

            if (allFromStock && random.Chance(0.8))
            {
                at = at.AddDays(random.Next(1, 5));
            }
            else
            {
                at = at.AddDays(random.Next(1, 4));
                path.Add((OrderStatus.InProduction, at, Admin, null));
                at = at.AddDays(random.Next(20, 41));
            }

            path.Add((OrderStatus.ReadyForDelivery, at, Admin, null));
            at = at.AddDays(random.Next(1, 4));
            path.Add((OrderStatus.DeliveryScheduled, at, Admin, "תואם בטלפון"));
            at = at.AddDays(random.Next(2, 8));
            plannedDelivery = at;
            path.Add((OrderStatus.Delivered, at, Admin, null));

            if (random.Chance(0.02))
            {
                path.Add((OrderStatus.Returned, at.AddDays(random.Next(3, 15)), Admin, "החזר כספי בוצע בנדרים פלוס"));
            }
            else if (random.Chance(0.04))
            {
                // ביטול אחרי התשלום ולפני תיאום ההובלה: מ"שולמה", "בייצור" או "מוכנה להובלה".
                var scheduledIndex = path.FindIndex(p => p.Status == OrderStatus.DeliveryScheduled);
                var cancelAfter = random.Next(1, scheduledIndex);
                var cancelAt = path[cancelAfter].At.AddDays(random.Next(1, 5));
                path.RemoveRange(cancelAfter + 1, path.Count - cancelAfter - 1);
                path.Add((OrderStatus.Cancelled, cancelAt, Admin, "בוטל לבקשת הלקוח, החזר כספי בנדרים פלוס"));
            }
        }

        var reached = path.Where(p => p.At <= anchorUtc).ToList();
        for (var i = 0; i < reached.Count; i++)
        {
            order.StatusHistory.Add(new OrderStatusHistory
            {
                PreviousStatus = i == 0 ? null : reached[i - 1].Status,
                NewStatus = reached[i].Status,
                ChangedAt = reached[i].At,
                ChangedBy = reached[i].By,
                Note = reached[i].Note,
            });
        }

        var last = reached[^1];
        order.Status = last.Status;
        order.UpdatedAt = last.At;
        order.PaidAt = reached.Where(p => p.Status == OrderStatus.Paid).Select(p => (DateTime?)p.At).FirstOrDefault();
        order.CancelledAt = last.Status == OrderStatus.Cancelled ? last.At : null;

        // מלאי ירד רק בהזמנה ששולמה, וחזר בביטול או בהחזרה, שבהם גם ההחזר הכספי מלא.
        if (order.PaidAt is null || last.Status is OrderStatus.Cancelled or OrderStatus.Returned)
        {
            order.Items.ForEach(i => i.StockTaken = 0);
        }

        if (order.PaidAt is not null && last.Status is OrderStatus.Cancelled or OrderStatus.Returned)
        {
            order.RefundedAmount = order.Total;
            order.CancellationFee = 0;
            order.RefundedAt = last.At;
            order.Refunds.Add(new OrderRefundEntry { Amount = order.Total, RecordedAt = last.At, RecordedBy = Admin });
        }

        return plannedDelivery;
    }

    /// <summary>ה-Snapshot של האפשרויות לשורת הזמנה, למשל {"צבע":"אפור","מידת מזרן":"90/190"}.</summary>
    public static string OptionsJson(IEnumerable<(string Attribute, string Option)> options) =>
        JsonSerializer.Serialize(options.ToDictionary(o => o.Attribute, o => o.Option));
}
