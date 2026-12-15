using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>סדר רשימת ההזמנות בניהול. DeliveryDate: הזמנות בלי תאריך הובלה בסוף.</summary>
public enum AdminOrderSort { CreatedAt, OrderNumber, Total, DeliveryDate }

/// <summary>
/// סינון, חיפוש, מיון ודפדוף של רשימת ההזמנות בניהול (F29). הכול מתורגם לשאילתה אחת במסד.
/// </summary>
public sealed record AdminOrderFilter
{
    /// <summary>הסטטוסים שמוצגים. ריק = כל הסטטוסים.</summary>
    public IReadOnlyCollection<OrderStatus> Statuses { get; init; } = [];

    /// <summary>תחילת הטווח (כולל), ב-UTC.</summary>
    public DateTime? CreatedFromUtc { get; init; }

    /// <summary>סוף הטווח (לא כולל), ב-UTC.</summary>
    public DateTime? CreatedBeforeUtc { get; init; }

    /// <summary>חיפוש בספרות: מספר הזמנה מדויק, או תחילת מספר הטלפון.</summary>
    public string? Digits { get; init; }

    /// <summary>חיפוש בשם: כל מילה חייבת להיות תחילת השם הפרטי או שם המשפחה.</summary>
    public IReadOnlyList<string> NameTerms { get; init; } = [];

    public AdminOrderSort Sort { get; init; } = AdminOrderSort.CreatedAt;
    public bool Descending { get; init; } = true;

    public int Skip { get; init; }
    public int Take { get; init; }
}
