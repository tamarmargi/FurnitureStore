using Store.DAL.Entities;

namespace Store.BL.Dtos.Payments;

/// <summary>
/// עסקה מנדרים פלוס אחרי שתורגמה מהפורמט שלהם (D82): מ-callback שהמקור שלו אומת (חתימה), או מההתאמה מול היסטוריית
/// העסקאות. HistoryId = מזהה העסקה בהיסטוריה (ID), ייחודי לכל חיוב; CreatedId = העסקה שהאתר פתח להזמנה
/// (CreateTransaction), שלפיה נמצאת ההזמנה ב-callback; OrderNumber = ההזמנה שההתאמה מצאה (מההערה "הזמנה N").
/// Approved = Status OK; ניסיון שנכשל (Approved=false) לא נרשם. Temporary = עסקה זמנית בלי מספר אישור (לא חויבה עדיין).
/// RawPayload = השדות שהתקבלו, בלי נתוני כרטיס.
/// </summary>
public sealed record PaymentNotification(
    string? HistoryId,
    string? CreatedId,
    bool Approved,
    decimal? Amount,
    int? Installments,
    string? Param2,
    string? Confirmation,
    string RawPayload,
    PaymentSource Source = PaymentSource.Callback,
    int? OrderNumber = null,
    bool Temporary = false);
