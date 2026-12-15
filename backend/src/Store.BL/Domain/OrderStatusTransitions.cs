using Store.DAL.Entities;

namespace Store.BL.Domain;

/// <summary>
/// טבלת מעברי הסטטוס של הזמנה, במקום אחד (תוכנית העבודה, "סטטוסי הזמנה ומעברים מותרים"). מעבר ל-Paid קורה רק
/// ב-callback של נדרים פלוס, ולכן אינו מותר כאן למנהלת. כל מעבר אחר מחזיר 422.
/// </summary>
public static class OrderStatusTransitions
{
    private static readonly Dictionary<OrderStatus, OrderStatus[]> AdminTransitions = new()
    {
        [OrderStatus.PendingPayment] = [OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.InProduction, OrderStatus.ReadyForDelivery, OrderStatus.Cancelled],
        [OrderStatus.InProduction] = [OrderStatus.ReadyForDelivery, OrderStatus.Cancelled],
        [OrderStatus.ReadyForDelivery] = [OrderStatus.DeliveryScheduled, OrderStatus.Cancelled],
        [OrderStatus.DeliveryScheduled] = [OrderStatus.Delivered, OrderStatus.ReadyForDelivery],
        [OrderStatus.Delivered] = [OrderStatus.Returned],
        [OrderStatus.Cancelled] = [],
        [OrderStatus.Returned] = [],
    };

    /// <summary>הזמנות שדורשות טיפול: שולמו ועוד לא נמסרו. ברירת המחדל של רשימת ההזמנות בניהול.</summary>
    public static readonly IReadOnlyList<OrderStatus> Active =
        [OrderStatus.Paid, OrderStatus.InProduction, OrderStatus.ReadyForDelivery, OrderStatus.DeliveryScheduled];

    /// <summary>הסטטוסים שהמנהלת יכולה להעביר אליהם את ההזמנה מהסטטוס הנוכחי.</summary>
    public static IReadOnlyList<OrderStatus> AllowedFrom(OrderStatus from) => AdminTransitions[from];

    /// <summary>האם המנהלת יכולה להעביר הזמנה מ-from ל-to.</summary>
    public static bool CanMove(OrderStatus from, OrderStatus to) => AdminTransitions[from].Contains(to);

    /// <summary>מעבר לתיאום הובלה מחייב תאריך וחלון שעות.</summary>
    public static bool RequiresDelivery(OrderStatus to) => to == OrderStatus.DeliveryScheduled;

    /// <summary>ביטול והחזרה מחייבים הערה (למשל איך בוצע ההחזר הכספי בנדרים פלוס).</summary>
    public static bool RequiresNote(OrderStatus to) => to is OrderStatus.Cancelled or OrderStatus.Returned;

    /// <summary>
    /// ביטול או החזרה של הזמנה ששולמה מחזירים את המלאי שירד בתשלום. הזמנה שלא שולמה לא הורידה מלאי.
    /// </summary>
    public static bool RestoresStock(OrderStatus from, OrderStatus to) =>
        RequiresNote(to) && from != OrderStatus.PendingPayment;

    /// <summary>שם הסטטוס בעברית, להודעות למנהלת.</summary>
    public static string Label(OrderStatus status) => status switch
    {
        OrderStatus.PendingPayment => "ממתינה לתשלום",
        OrderStatus.Paid => "שולמה",
        OrderStatus.InProduction => "בייצור",
        OrderStatus.ReadyForDelivery => "מוכנה להובלה",
        OrderStatus.DeliveryScheduled => "תואמה הובלה",
        OrderStatus.Delivered => "נמסרה",
        OrderStatus.Cancelled => "בוטלה",
        OrderStatus.Returned => "הוחזרה",
        _ => status.ToString(),
    };

    /// <summary>מזהה סטטוס מטקסט (בלי תלות באותיות גדולות או קטנות), רק מתוך הערכים המוגדרים. null אם לא מוכר.</summary>
    public static OrderStatus? Parse(string? value) =>
        Enum.TryParse<OrderStatus>(value, ignoreCase: true, out var status)
        && Enum.IsDefined(status)
        && !int.TryParse(value, out _)
            ? status
            : null;
}
