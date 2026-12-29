using Store.DAL.Entities;

namespace Store.BL.Results;

/// <summary>
/// תוצאת טיפול בעסקה מנדרים פלוס (D82). נדרים פלוס שולחת callback פעם אחת בלבד ולא מנסה שוב, ולכן כל מקרה שטופל
/// עונה 200; עסקה שלא נקלטה נמצאת בהתאמה מול היסטוריית העסקאות.
/// </summary>
public abstract record PaymentCallbackResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים, וה-switch ב-Controller מכסה את כולם.</summary>
    private PaymentCallbackResult() { }

    /// <summary>ההזמנה סומנה כשולמה.</summary>
    public sealed record Paid(int OrderNumber) : PaymentCallbackResult;

    /// <summary>העסקה כבר נרשמה קודם (callback כפול). לא השתנה כלום. OrderNumber = ההזמנה שלה, אם יש.</summary>
    public sealed record AlreadyProcessed(int? OrderNumber) : PaymentCallbackResult;

    /// <summary>ניסיון תשלום שנכשל (כרטיס שסורב, שלב ביניים כמו בקשת קאפצ'ה). לא נרשם, והלקוח יכול לנסות שוב.</summary>
    public sealed record AttemptFailed : PaymentCallbackResult;

    /// <summary>העסקה נשמרה, אבל ההזמנה לא סומנה כשולמה: דורשת טיפול של המנהלת.</summary>
    public sealed record Recorded(int? OrderNumber, PaymentTransactionStatus Status, PaymentAttentionReason Reason)
        : PaymentCallbackResult;

    /// <summary>נתונים השתנו במקביל שוב ושוב. העסקה תיקלט בהתאמה הבאה מול ההיסטוריה.</summary>
    public sealed record Busy : PaymentCallbackResult;
}
