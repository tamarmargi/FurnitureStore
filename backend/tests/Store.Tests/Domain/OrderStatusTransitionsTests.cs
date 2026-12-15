using Store.BL.Domain;
using Store.DAL.Entities;

namespace Store.Tests.Domain;

/// <summary>טבלת מעברי הסטטוס (תוכנית העבודה): כל מעבר מותר עובר, וכל מעבר אחר נכשל.</summary>
public sealed class OrderStatusTransitionsTests
{
    private static readonly HashSet<(OrderStatus From, OrderStatus To)> Allowed =
    [
        (OrderStatus.PendingPayment, OrderStatus.Cancelled),
        (OrderStatus.Paid, OrderStatus.InProduction),
        (OrderStatus.Paid, OrderStatus.ReadyForDelivery),
        (OrderStatus.Paid, OrderStatus.Cancelled),
        (OrderStatus.InProduction, OrderStatus.ReadyForDelivery),
        (OrderStatus.InProduction, OrderStatus.Cancelled),
        (OrderStatus.ReadyForDelivery, OrderStatus.DeliveryScheduled),
        (OrderStatus.ReadyForDelivery, OrderStatus.Cancelled),
        (OrderStatus.DeliveryScheduled, OrderStatus.Delivered),
        (OrderStatus.DeliveryScheduled, OrderStatus.ReadyForDelivery),
        (OrderStatus.Delivered, OrderStatus.Returned),
    ];

    /// <summary>כל זוג סטטוסים: מותר רק אם הוא בטבלה. מעבר ל-Paid אף פעם לא מותר למנהלת (רק ב-callback).</summary>
    [Fact]
    public void CanMove_MatchesTableForEveryPair()
    {
        foreach (var from in Enum.GetValues<OrderStatus>())
        {
            foreach (var to in Enum.GetValues<OrderStatus>())
            {
                Assert.True(Allowed.Contains((from, to)) == OrderStatusTransitions.CanMove(from, to), $"{from} -> {to}");
            }
        }

        Assert.DoesNotContain(Enum.GetValues<OrderStatus>(), s => OrderStatusTransitions.CanMove(s, OrderStatus.Paid));
    }

    /// <summary>מלאי חוזר רק בביטול או בהחזרה של הזמנה ששולמה.</summary>
    [Theory]
    [InlineData(OrderStatus.Paid, OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.DeliveryScheduled, OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.ReadyForDelivery, OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Returned, true)]
    [InlineData(OrderStatus.PendingPayment, OrderStatus.Cancelled, false)]
    [InlineData(OrderStatus.Paid, OrderStatus.InProduction, false)]
    public void RestoresStock_OnlyForPaidOrders(OrderStatus from, OrderStatus to, bool expected)
    {
        var restores = OrderStatusTransitions.CanMove(from, to) && OrderStatusTransitions.RestoresStock(from, to);

        Assert.Equal(expected, restores);
    }

    /// <summary>זיהוי סטטוס מטקסט: בלי תלות באותיות, ובלי מספרים או ערכים לא מוכרים.</summary>
    [Theory]
    [InlineData("Paid", OrderStatus.Paid)]
    [InlineData("inproduction", OrderStatus.InProduction)]
    [InlineData("1", null)]
    [InlineData("Shipped", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Parse_AcceptsOnlyKnownNames(string? value, OrderStatus? expected)
    {
        Assert.Equal(expected, OrderStatusTransitions.Parse(value));
    }
}
