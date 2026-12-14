namespace Store.DAL.External.Nedarim;

/// <summary>
/// עסקה כפי שנדרים פלוס מחזירה אותה בשאילתה מהשרת (לא כפי שהגיעה ב-callback, שאפשר לזייף, D14).
/// Param1/Param2 = מה שהאתר שלח ל-iframe (מספר ההזמנה והטוקן החד-פעמי), אם נדרים פלוס מחזירה אותם.
/// </summary>
public sealed record NedarimTransaction(
    string TransactionId,
    bool IsApproved,
    decimal Amount,
    int Installments,
    string? ApprovalNumber,
    string? Param1,
    string? Param2);

/// <summary>
/// גישה לנדרים פלוס מהשרת (D19). כרגע רק אימות של עסקה שהגיעה ב-callback; ההתאמה היומית (T-35) תוסיף כאן
/// את היסטוריית העסקאות.
/// </summary>
public interface INedarimClient
{
    /// <summary>
    /// העסקה לפי המזהה שלה, כפי שהיא רשומה בנדרים פלוס. null כשאי אפשר לאמת: העסקה לא נמצאה, נדרים פלוס לא זמינה,
    /// או שעוד אין פרטי חיבור.
    /// </summary>
    Task<NedarimTransaction?> GetTransactionAsync(string transactionId, CancellationToken ct);
}

/// <summary>
/// המימוש עד שיתקבלו מנדרים פלוס פרטי המוסד, מפתח ה-API והתיעוד הרשמי (T-33/T-34): אף עסקה לא מאומתת, ולכן אף
/// הזמנה לא מסומנת כשולמה מ-callback בלבד. העסקאות נשמרות כ-Unverified ומוצגות למנהלת.
/// </summary>
public sealed class UnconfiguredNedarimClient : INedarimClient
{
    /// <summary>תמיד null: אין עדיין דרך לאמת מול נדרים פלוס.</summary>
    public Task<NedarimTransaction?> GetTransactionAsync(string transactionId, CancellationToken ct) =>
        Task.FromResult<NedarimTransaction?>(null);
}
