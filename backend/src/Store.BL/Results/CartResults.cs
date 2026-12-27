using Store.BL.Dtos.Cart;

namespace Store.BL.Results;

/// <summary>תוצאת פעולה על הסל (הוספה, שינוי כמות, הסרה). רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record CartCommandResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private CartCommandResult() { }

    /// <summary>
    /// הפעולה הצליחה. GuestToken = הטוקן של סל האורח, כדי לחדש את העוגייה ל-30 יום; null לסל של משתמש מחובר.
    /// </summary>
    public sealed record Success(CartDto Cart, Guid? GuestToken) : CartCommandResult;

    /// <summary>המוצר לא קיים, לא מוצג, או נמכר רק לפי הצעת מחיר.</summary>
    public sealed record ProductUnavailable : CartCommandResult;

    /// <summary>הווריאציה אזלה, או שהכמות המבוקשת גדולה מהמלאי. הכמות במלאי לא נחשפת.</summary>
    public sealed record OutOfStock : CartCommandResult;

    /// <summary>הסל השתנה שוב ושוב בבקשות מקבילות, גם אחרי ניסיונות חוזרים. הלקוח יכול לנסות שוב.</summary>
    public sealed record Conflict : CartCommandResult;

    /// <summary>השורה לא נמצאה בסל של הלקוח.</summary>
    public sealed record ItemNotFound : CartCommandResult;

    /// <summary>הקופון לא קיים, לא פעיל, לא בתוקף או נוצל עד הסוף. Message = הסבר ללקוח.</summary>
    public sealed record CouponRejected(string Message) : CartCommandResult;

    /// <summary>החשבון של העוגייה נמחק (במכשיר אחר, D81), ואין למי ליצור סל.</summary>
    public sealed record AccountGone : CartCommandResult;
}
