using Store.DAL.Entities;

namespace Store.BL.Results;

/// <summary>
/// תוצאת טיפול ב-callback של תשלום. נדרים פלוס מקבלת 200 בכל המקרים שטופלו (גם כפילות וגם חריגה שנשמרה לטיפול),
/// כדי שלא תשלח שוב; Busy = 503, כדי שתנסה שוב.
/// </summary>
public abstract record PaymentCallbackResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private PaymentCallbackResult() { }

    /// <summary>ההזמנה סומנה כשולמה.</summary>
    public sealed record Paid(int OrderNumber) : PaymentCallbackResult;

    /// <summary>העסקה כבר נרשמה קודם (callback כפול). לא השתנה כלום.</summary>
    public sealed record AlreadyProcessed : PaymentCallbackResult;

    /// <summary>
    /// לא היה אפשר לאמת את העסקה מול נדרים פלוס (לא נמצאה, לא זמינה, או שאין עדיין פרטי חיבור). לא נשמר כלום,
    /// ונדרים פלוס תנסה שוב (503), כדי שתשלום אמיתי לא יינעל כ"לא מאומת".
    /// </summary>
    public sealed record Unverified : PaymentCallbackResult;

    /// <summary>העסקה נשמרה, אבל ההזמנה לא סומנה כשולמה: נדחתה, או שדורשת טיפול של המנהלת.</summary>
    public sealed record Recorded(PaymentTransactionStatus Status, PaymentAttentionReason Reason) : PaymentCallbackResult;

    /// <summary>נתונים השתנו במקביל שוב ושוב. נדרים פלוס תנסה שוב.</summary>
    public sealed record Busy : PaymentCallbackResult;
}
