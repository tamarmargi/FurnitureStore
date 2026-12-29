using Store.BL.Dtos.Cart;
using Store.BL.Dtos.Orders;

namespace Store.BL.Results;

/// <summary>תוצאת יצירת הזמנה מהסל. רשימה סגורה: ה-Controller ממפה כל מקרה לקוד HTTP.</summary>
public abstract record CreateOrderResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private CreateOrderResult() { }

    /// <summary>ההזמנה נוצרה וממתינה לתשלום.</summary>
    public sealed record Created(CheckoutDto Checkout) : CreateOrderResult;

    /// <summary>הסל ריק.</summary>
    public sealed record EmptyCart : CreateOrderResult;

    /// <summary>יש בסל שורה שאי אפשר לקנות (אזלה, הוסתרה, כמות או בחירה לא זמינה). Cart מראה איזו.</summary>
    public sealed record CartNotReady(CartDto Cart) : CreateOrderResult;

    /// <summary>
    /// הסל התאחד עכשיו עם פריטים שהיו בחשבון (התחברות בעמוד הקופה). ההזמנה לא נוצרה, כדי שהלקוח יראה את הסל ויאשר.
    /// </summary>
    public sealed record CartChanged(CartDto Cart) : CreateOrderResult;

    /// <summary>הסל או הזמנה ממתינה ממנו השתנו במקביל שוב ושוב. הלקוח יכול לנסות שוב.</summary>
    public sealed record Conflict : CreateOrderResult;
}

/// <summary>תוצאת פתיחה מחדש של חלון התשלום להזמנה קיימת. רשימה סגורה.</summary>
public abstract record OpenPaymentResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private OpenPaymentResult() { }

    /// <summary>חלון התשלום מוכן.</summary>
    public sealed record Opened(PaymentRequestDto Payment) : OpenPaymentResult;

    /// <summary>אין הזמנה עם הטוקן הזה.</summary>
    public sealed record NotFound : OpenPaymentResult;

    /// <summary>ההזמנה כבר לא ממתינה לתשלום (שולמה או בוטלה).</summary>
    public sealed record NotPending : OpenPaymentResult;

    /// <summary>נדרים פלוס לא זמינה כרגע, או שאין עדיין פרטי חיבור.</summary>
    public sealed record Unavailable : OpenPaymentResult;
}
