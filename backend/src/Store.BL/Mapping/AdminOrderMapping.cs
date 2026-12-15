using Store.BL.Domain;
using Store.BL.Dtos.Orders;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Mapping;

/// <summary>המרה משורות ה-Repository של ההזמנות ל-DTOs של ממשק הניהול.</summary>
public static class AdminOrderMapping
{
    /// <summary>שורה ברשימה.</summary>
    public static AdminOrderListItemDto ToListItem(AdminOrderListRow row) => new(
        row.Id,
        row.OrderNumber,
        row.CreatedAt,
        $"{row.FirstName} {row.LastName}",
        row.Phone,
        row.City,
        row.Total,
        row.Status.ToString(),
        row.PaidAt is not null,
        row.DeliveryDate,
        row.DeliveryWindow,
        row.HasInternalNotes,
        row.NeedsAttention,
        PaymentState(row),
        row.Installments,
        RowVersions.Encode(row.RowVersion));

    /// <summary>
    /// סיכום התשלום לעמודה ברשימה: התראה פתוחה גוברת על הכול (גם על הזמנה ששולמה), אחר כך שולמה ובוטלה או הוחזרה
    /// (PaidAt נשאר גם אחרי ביטול), שולמה, ממתינה, או כלום.
    /// </summary>
    private static string PaymentState(AdminOrderListRow row) =>
        row.NeedsAttention ? "NeedsAttention"
        : row.PaidAt is not null && OrderStatusTransitions.RequiresNote(row.Status) ? "PaidCancelled"
        : row.PaidAt is not null ? "Approved"
        : row.Status == OrderStatus.PendingPayment ? "Pending"
        : "None";

    /// <summary>מסך ההזמנה, עם המעברים שמותרים מהסטטוס הנוכחי.</summary>
    public static AdminOrderDetailsDto ToDetails(AdminOrderDetailsRow row) => new(
        row.Id,
        row.OrderNumber,
        row.Status.ToString(),
        OrderStatusTransitions.AllowedFrom(row.Status).Select(s => s.ToString()).ToList(),
        row.CreatedAt,
        row.UpdatedAt,
        row.PaidAt,
        row.CancelledAt,
        row.RefundedAmount is { } refunded
            ? new AdminRefundDto(refunded, row.CancellationFee ?? 0, row.RefundedAt)
            : null,
        new AdminOrderCustomerDto(
            row.FirstName, row.LastName, row.Phone, row.Email, row.City, row.Street, row.Floor, row.HasElevator,
            row.DeliveryNotes),
        row.Subtotal,
        row.Discount,
        row.DeliveryFee,
        row.Total,
        row.Installments,
        row.CouponCode,
        row.DeliveryDate,
        row.DeliveryWindow,
        row.InternalNotes,
        RowVersions.Encode(row.RowVersion),
        row.Items
            .Select(i => new AdminOrderItemDto(
                i.ProductId, i.Name, i.Sku, OrderSnapshot.Describe(i.OptionsSnapshot), i.UnitPrice, i.Quantity, i.LineTotal))
            .ToList(),
        row.Payments.Select(ToPayment).ToList());

    /// <summary>עסקה מנדרים פלוס, במסך ההזמנה וברשימת התשלומים לטיפול. בלי RawPayload.</summary>
    public static AdminPaymentDto ToPayment(AdminPaymentRow p) => new(
        p.Id,
        p.OrderId,
        p.OrderNumber,
        p.ProviderTransactionId,
        p.Amount,
        p.Installments,
        p.ApprovalNumber,
        p.Status.ToString(),
        p.Source.ToString(),
        p.AttentionReason.ToString(),
        p.AttentionReason != PaymentAttentionReason.None && p.ResolvedAt is null,
        p.ReceivedAt,
        p.ResolvedAt,
        p.ResolvedBy,
        p.ResolutionNote,
        RowVersions.Encode(p.RowVersion));

    /// <summary>רשומה בהיסטוריה.</summary>
    public static OrderHistoryEntryDto ToHistoryEntry(OrderHistoryRow row) => new(
        row.PreviousStatus?.ToString(),
        row.NewStatus.ToString(),
        row.ChangedAt,
        row.ChangedBy,
        row.Note);
}
