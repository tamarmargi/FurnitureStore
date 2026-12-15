using Store.BL.Dtos.Orders;

namespace Store.BL.Results;

/// <summary>תוצאת סגירת התראה על עסקה. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record ResolvePaymentResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private ResolvePaymentResult() { }

    /// <summary>ההתראה נסגרה. Payment = המצב החדש, עם ה-RowVersion החדש.</summary>
    public sealed record Success(AdminPaymentDto Payment) : ResolvePaymentResult;

    /// <summary>אין עסקה כזו.</summary>
    public sealed record NotFound : ResolvePaymentResult;

    /// <summary>העסקה השתנתה מאז שנטענה (RowVersion אחר), למשל callback נוסף או מנהלת אחרת. Current = המצב העדכני.</summary>
    public sealed record Conflict(AdminPaymentDto Current) : ResolvePaymentResult;

    /// <summary>אין מה לסגור: העסקה תקינה, או שההתראה כבר נסגרה. Message = הסבר למנהלת.</summary>
    public sealed record NothingToResolve(string Message) : ResolvePaymentResult;
}
