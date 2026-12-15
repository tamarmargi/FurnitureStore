using Store.BL.Dtos.Common;

namespace Store.BL.Dtos.Orders;

/// <summary>
/// פרמטרי רשימת ההזמנות בניהול (F29), מה-Query String:
/// <c>?status=Paid&amp;status=InProduction&amp;from=2026-12-01&amp;to=2026-12-15&amp;q=כהן&amp;sort=createdAt&amp;dir=desc&amp;page=1</c>.
/// </summary>
public sealed class AdminOrderQueryParameters : PagedQuery
{
    public const int MaxPageSize = 100;
    public const int DefaultAdminPageSize = 25;

    /// <summary>ברירת מחדל של 25 הזמנות בעמוד.</summary>
    public AdminOrderQueryParameters() => PageSize = DefaultAdminPageSize;

    /// <summary>
    /// סטטוסים, כפרמטר חוזר. בלי ערך: רק הזמנות שדורשות טיפול (שולמה, בייצור, מוכנה, תואמה הובלה). "all" = הכול.
    /// </summary>
    public List<string> Status { get; set; } = [];

    /// <summary>מתאריך (כולל), לפי שעון ישראל.</summary>
    public DateOnly? From { get; set; }

    /// <summary>עד תאריך (כולל), לפי שעון ישראל.</summary>
    public DateOnly? To { get; set; }

    /// <summary>חיפוש: מספר הזמנה, טלפון (או תחילתו), או שם (תחילת שם פרטי או משפחה).</summary>
    public string? Q { get; set; }

    /// <summary>createdAt (ברירת מחדל), orderNumber, total, deliveryDate.</summary>
    public string? Sort { get; set; }

    /// <summary>asc או desc. בלי ערך: תאריך הובלה עולה, והשאר יורד.</summary>
    public string? Dir { get; set; }
}

/// <summary>
/// שורה ברשימת ההזמנות. Status הוא שם הסטטוס (Paid, InProduction...). PaymentState לעמודת התשלום (F34):
/// NeedsAttention (יש התראת תשלום פתוחה), PaidCancelled (שולמה ובוטלה או הוחזרה; ההחזר במסך ההזמנה), Approved
/// (שולמה; Installments = מספר התשלומים), Pending (ממתינה לתשלום),
/// או None (לא שולמה ולא ממתינה, למשל בוטלה). RowVersion ב-Base64, לעדכון.
/// </summary>
public sealed record AdminOrderListItemDto(
    int Id,
    int OrderNumber,
    DateTime CreatedAt,
    string CustomerName,
    string Phone,
    string City,
    decimal Total,
    string Status,
    bool IsPaid,
    DateOnly? DeliveryDate,
    string? DeliveryWindow,
    bool HasInternalNotes,
    bool NeedsAttention,
    string PaymentState,
    int Installments,
    string RowVersion);

/// <summary>
/// מסך ההזמנה בניהול: פרטי הלקוח והכתובת, הסכומים, השורות, העסקאות מנדרים פלוס, ההובלה וההערות הפנימיות.
/// AllowedNextStatuses = הכפתורים שאפשר להציג לפי טבלת המעברים.
/// </summary>
public sealed record AdminOrderDetailsDto(
    int Id,
    int OrderNumber,
    string Status,
    IReadOnlyList<string> AllowedNextStatuses,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? PaidAt,
    DateTime? CancelledAt,
    AdminRefundDto? Refund,
    AdminOrderCustomerDto Customer,
    decimal Subtotal,
    decimal Discount,
    decimal DeliveryFee,
    decimal Total,
    int Installments,
    string? CouponCode,
    DateOnly? DeliveryDate,
    string? DeliveryWindow,
    string? InternalNotes,
    string RowVersion,
    IReadOnlyList<AdminOrderItemDto> Items,
    IReadOnlyList<AdminPaymentDto> Payments);

/// <summary>ההחזר הכספי שתועד בביטול או בהחזרה של הזמנה ששולמה (D31). RefundedAt = מתי תועד החזר גדול מ-0.</summary>
public sealed record AdminRefundDto(decimal RefundedAmount, decimal CancellationFee, DateTime? RefundedAt);

/// <summary>פרטי המזמין והכתובת להובלה.</summary>
public sealed record AdminOrderCustomerDto(
    string FirstName,
    string LastName,
    string Phone,
    string Email,
    string City,
    string Street,
    string? Floor,
    bool HasElevator,
    string? DeliveryNotes);

/// <summary>שורה בהזמנה, כפי שנשמרה בזמן ההזמנה. Options = הבחירות כטקסט קריא.</summary>
public sealed record AdminOrderItemDto(
    int? ProductId,
    string Name,
    string Sku,
    string Options,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

/// <summary>
/// עסקה מנדרים פלוס (F34), במסך ההזמנה וברשימת התשלומים לטיפול. Status = מה נדרים פלוס אישרה; Source = callback
/// או ההתאמה היומית; AttentionReason = None לעסקה תקינה; NeedsAttention = יש סיבה ועוד לא טופלה. OrderId ו-OrderNumber
/// ריקים כשאין לעסקה הזמנה. ResolvedAt/By/Note = מתי, מי ומה נכתב כשההתראה נסגרה.
/// </summary>
public sealed record AdminPaymentDto(
    int Id,
    int? OrderId,
    int? OrderNumber,
    string TransactionId,
    decimal Amount,
    int Installments,
    string? ApprovalNumber,
    string Status,
    string Source,
    string AttentionReason,
    bool NeedsAttention,
    DateTime ReceivedAt,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    string? ResolutionNote,
    string RowVersion);

/// <summary>רשומה בהיסטוריית הסטטוסים (R7). PreviousStatus = null ביצירת ההזמנה.</summary>
public sealed record OrderHistoryEntryDto(
    string? PreviousStatus,
    string NewStatus,
    DateTime ChangedAt,
    string ChangedBy,
    string? Note);

/// <summary>
/// עדכון סטטוס של הזמנה אחת (R6). RowVersion כפי שהתקבל ברשימה או בפרטים. מעבר ל-DeliveryScheduled מחייב תאריך
/// וחלון שעות מהרשימה הקבועה; ביטול והחזרה מחייבים הערה, ובהזמנה ששולמה גם סכום החזר (0 מותר) ודמי ביטול (רשות).
/// </summary>
public sealed record UpdateOrderStatusRequest(
    string NewStatus,
    string RowVersion,
    string? Note = null,
    DateOnly? DeliveryDate = null,
    string? DeliveryWindow = null,
    decimal? RefundedAmount = null,
    decimal? CancellationFee = null);

/// <summary>
/// עדכון חלקי של הזמנה: כל שדה null = בלי שינוי. InternalNotes ריק ("") = מחיקת ההערות. DeliveryDate ו-DeliveryWindow
/// יחד, רק בהזמנה שתואמה לה הובלה (דחיית ההובלה). RefundedAmount ו-CancellationFee רק בהזמנה ששולמה ובוטלה או
/// הוחזרה (למשל כשההחזר בוצע אחרי הביטול).
/// </summary>
public sealed record UpdateOrderDetailsRequest(
    string RowVersion,
    string? InternalNotes = null,
    DateOnly? DeliveryDate = null,
    string? DeliveryWindow = null,
    decimal? RefundedAmount = null,
    decimal? CancellationFee = null);

/// <summary>עדכון סטטוס של עד 100 הזמנות (R8). תיאום הובלה לא אפשרי כאן, כי לכל הזמנה תאריך משלה.</summary>
public sealed record BulkUpdateOrderStatusRequest(
    string NewStatus,
    IReadOnlyList<BulkOrderItem> Items,
    string? Note = null);

/// <summary>הזמנה אחת בבקשת Bulk.</summary>
public sealed record BulkOrderItem(int Id, string RowVersion);

/// <summary>תוצאות פריט אחרי פריט (Partial Success, D5).</summary>
public static class BulkItemResults
{
    public const string Updated = "updated";
    public const string NotFound = "notFound";
    public const string Conflict = "conflict";
    public const string InvalidTransition = "invalidTransition";
}

/// <summary>חלונות השעות לתיאום הובלה, לרשימה הנפתחת במסך.</summary>
public sealed record DeliveryWindowsDto(IReadOnlyList<string> Windows);

/// <summary>תוצאת Bulk: כמה עודכנו, כמה לא, ומה קרה לכל פריט.</summary>
public sealed record BulkUpdateResultDto(int Updated, int Failed, IReadOnlyList<BulkItemResultDto> Results);

/// <summary>
/// תוצאה לפריט: Result אחד מ-<see cref="BulkItemResults"/>; RowVersion החדש כשעודכן; CurrentStatus בהתנגשות או
/// במעבר לא מותר; Error הסבר קצר.
/// </summary>
public sealed record BulkItemResultDto(
    int Id,
    string Result,
    string? RowVersion = null,
    string? CurrentStatus = null,
    string? Error = null);
