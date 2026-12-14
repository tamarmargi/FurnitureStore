namespace Store.BL.Dtos.Payments;

/// <summary>
/// ה-callback מנדרים פלוס אחרי שתורגם מהפורמט שלהם (T-34). זה רק "רמז" לבדיקה: הסכום והסטטוס נלקחים מהאימות
/// מול נדרים פלוס (D14), לא מכאן. RawPayload = השדות שהתקבלו, בלי נתוני כרטיס, לתיעוד.
/// </summary>
public sealed record PaymentNotification(
    string TransactionId,
    string? Param1,
    string? Param2,
    decimal? Amount,
    string RawPayload);
