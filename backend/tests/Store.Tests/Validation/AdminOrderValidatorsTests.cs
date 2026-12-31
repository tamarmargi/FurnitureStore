using Microsoft.Extensions.Options;
using Store.BL;
using Store.BL.Domain;
using Store.BL.Dtos.Orders;
using Store.BL.Services.Orders;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.Tests.Validation;

/// <summary>בדיקות ה-Validators של ניהול ההזמנות, והתרגום של פרמטרי הרשימה לסינון.</summary>
public sealed class AdminOrderValidatorsTests
{
    private const string RowVersion = "AAAAAAAAB9E=";
    private static readonly IOptions<StoreOptions> Options =
        Microsoft.Extensions.Options.Options.Create(new StoreOptions { DeliveryWindows = ["08:00-12:00"] });

    /// <summary>בקשה תקינה עוברת; RowVersion לא תקין, ביטול בלי הערה ותאריך הובלה בלי תיאום הובלה נכשלים.</summary>
    [Theory]
    [InlineData("InProduction", RowVersion, null, false, true)]
    [InlineData("InProduction", "abc", null, false, false)]
    [InlineData("Cancelled", RowVersion, null, false, false)]
    [InlineData("Cancelled", RowVersion, "הוחזר", false, true)]
    [InlineData("InProduction", RowVersion, null, true, false)]
    [InlineData("DeliveryScheduled", RowVersion, null, true, true)]
    [InlineData("DeliveryScheduled", RowVersion, null, false, false)]
    public void UpdateStatus_Rules(string status, string rowVersion, string? note, bool withDelivery, bool valid)
    {
        var request = new UpdateOrderStatusRequest(status, rowVersion, note,
            withDelivery ? IsraelTime.Today().AddDays(1) : null, withDelivery ? "08:00-12:00" : null);

        var result = new UpdateOrderStatusRequestValidator(Options).Validate(request);

        Assert.Equal(valid, result.IsValid);
    }

    /// <summary>סכום החזר רק בביטול או בהחזרה, ולא שלילי.</summary>
    [Theory]
    [InlineData("Cancelled", 100, true)]
    [InlineData("Returned", 0, true)]
    [InlineData("Cancelled", -1, false)]
    [InlineData("InProduction", 100, false)]
    public void UpdateStatus_RefundRules(string status, int refund, bool valid)
    {
        var request = new UpdateOrderStatusRequest(status, RowVersion, "הערה", RefundedAmount: refund);

        Assert.Equal(valid, new UpdateOrderStatusRequestValidator(Options).Validate(request).IsValid);
    }

    /// <summary>בלי חלונות שעות בהגדרות אי אפשר לתאם הובלה.</summary>
    [Fact]
    public void UpdateStatus_NoConfiguredWindows_Fails()
    {
        var validator = new UpdateOrderStatusRequestValidator(Microsoft.Extensions.Options.Options.Create(new StoreOptions()));

        var result = validator.Validate(new UpdateOrderStatusRequest(
            "DeliveryScheduled", RowVersion, null, IsraelTime.Today(), "08:00-12:00"));

        Assert.Contains(result.Errors, e => e.PropertyName == "DeliveryWindow");
    }

    /// <summary>Bulk: 100 עובר, 101 לא; תיאום הובלה וסטטוס לא מוכר נכשלים.</summary>
    [Theory]
    [InlineData("InProduction", 100, true)]
    [InlineData("InProduction", 101, false)]
    [InlineData("InProduction", 0, false)]
    [InlineData("DeliveryScheduled", 1, false)]
    [InlineData("Shipped", 1, false)]
    public void Bulk_Rules(string status, int count, bool valid)
    {
        var items = Enumerable.Range(1, count).Select(i => new BulkOrderItem(i, RowVersion)).ToList();

        var result = new BulkUpdateOrderStatusRequestValidator().Validate(new BulkUpdateOrderStatusRequest(status, items));

        Assert.Equal(valid, result.IsValid);
    }

    /// <summary>
    /// בלי סטטוס = רק הזמנות לטיפול, ועם חיפוש = כל הסטטוסים; "all" = הכול; ספרות עם מקפים = חיפוש ספרות; "+972" הופך ל-0; טקסט = מילים של
    /// שם; מיון לפי תאריך הובלה עולה כברירת מחדל.
    /// </summary>
    [Fact]
    public void ToFilter_TranslatesQuery()
    {
        var active = AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters());
        var all = AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Status = ["all"] });
        var phone = AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Q = "+972-50-123" });
        var name = AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Q = "  רחל  כהן " });
        var mixed = AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Q = "רחל 050-12" });
        var delivery = AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Sort = "deliveryDate" });

        Assert.Equal(OrderStatusTransitions.Active, active.Statuses);
        Assert.Equal((true, AdminOrderSort.CreatedAt, 25), (active.Descending, active.Sort, active.Take));
        Assert.Empty(all.Statuses);
        Assert.Empty(phone.Statuses);
        Assert.Equal([OrderStatus.PendingPayment],
            AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Q = "10001", Status = ["PendingPayment"] }).Statuses);
        Assert.Equal(("050123", 0), (phone.Digits, phone.NameTerms.Count));
        Assert.Equal(["רחל", "כהן"], name.NameTerms);
        Assert.Equal("05012", mixed.Digits);
        Assert.Equal(["רחל"], mixed.NameTerms);
        Assert.Equal((AdminOrderSort.DeliveryDate, false), (delivery.Sort, delivery.Descending));
        Assert.Equal([OrderStatus.Paid], AdminOrderQueryService.ToFilter(new AdminOrderQueryParameters { Status = ["paid", "Paid"] }).Statuses);
    }
}
