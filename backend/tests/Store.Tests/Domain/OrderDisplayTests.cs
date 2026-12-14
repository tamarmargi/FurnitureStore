using Store.BL.Domain;
using Store.BL.Dtos.Orders;
using Store.BL.Services.Orders;
using Store.DAL.Entities;

namespace Store.Tests.Domain;

/// <summary>בדיקות התצוגה של הזמנה ללקוח: הסתרת המייל, שלב ההזמנה, ותיאור הבחירות מה-Snapshot.</summary>
public sealed class OrderDisplayTests
{
    /// <summary>המייל מוסתר כך שרק התו הראשון והדומיין נשארים, ובכתובת של תו אחד גם התו מוסתר.</summary>
    [Theory]
    [InlineData("sara@x.com", "s***@x.com")]
    [InlineData("s@x.com", "***@x.com")]
    [InlineData("@x.com", "***")]
    [InlineData("abc", "***")]
    public void MaskEmail(string email, string expected) =>
        Assert.Equal(expected, OrderQueryService.MaskEmail(email));

    /// <summary>ביטול או החזרה גוברים על תשלום, ותשלום מאושר = Paid.</summary>
    [Theory]
    [InlineData(OrderStatus.PendingPayment, false, OrderPhases.Processing)]
    [InlineData(OrderStatus.Paid, true, OrderPhases.Paid)]
    [InlineData(OrderStatus.InProduction, true, OrderPhases.Paid)]
    [InlineData(OrderStatus.Cancelled, false, OrderPhases.Cancelled)]
    [InlineData(OrderStatus.Cancelled, true, OrderPhases.Cancelled)]
    [InlineData(OrderStatus.Returned, true, OrderPhases.Cancelled)]
    public void Phase(OrderStatus status, bool paid, string expected) =>
        Assert.Equal(expected, OrderQueryService.PhaseOf(status, paid ? DateTime.UtcNow : null));

    /// <summary>הבחירות והתוספות בשורה אחת; Snapshot לא תקין מחזיר טקסט ריק במקום חריגה.</summary>
    [Theory]
    [InlineData("""{"choices":[{"name":"צבע","value":"אפור"}],"addons":[{"id":1,"name":"פינוי"}]}""", "צבע: אפור, פינוי")]
    [InlineData("""{"choices":[]}""", "")]
    [InlineData("[]", "")]
    [InlineData("not json", "")]
    public void SnapshotDescription(string json, string expected) =>
        Assert.Equal(expected, OrderSnapshot.Describe(json));
}
