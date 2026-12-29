namespace Store.DAL.External.Nedarim;

/// <summary>
/// פרטי החיבור לנדרים פלוס (הסעיף "Nedarim"). MosadId ו-ApiValid פותחים עסקאות לחלון התשלום (ApiValid אינו סוד);
/// ApiPassword (npk_...) הוא סוד, ומשמש רק את ההתאמה מול היסטוריית העסקאות.
/// </summary>
public sealed record NedarimClientOptions
{
    public const string SectionName = "Nedarim";

    /// <summary>מספר המוסד. מוסד הבדיקות של נדרים פלוס הוא 0.</summary>
    public string? MosadId { get; init; }

    /// <summary>סיסמת האימות לדף התשלום (מסך הגדרות > API > מפתחות API).</summary>
    public string? ApiValid { get; init; }

    /// <summary>מפתח ה-API של המוסד. ריק = בלי התאמה מול היסטוריית העסקאות.</summary>
    public string? ApiPassword { get; init; }

    /// <summary>הכתובת של שירותי נדרים פלוס.</summary>
    public string ApiBaseUrl { get; init; } = "https://matara.pro";

    /// <summary>האם אפשר לפתוח עסקאות (יש מוסד וסיסמת אימות).</summary>
    public bool CanCreateTransactions => !string.IsNullOrWhiteSpace(MosadId) && !string.IsNullOrWhiteSpace(ApiValid);

    /// <summary>האם יש מוסד ומפתח API לקריאת היסטוריית העסקאות.</summary>
    public bool CanReadHistory => !string.IsNullOrWhiteSpace(MosadId) && !string.IsNullOrWhiteSpace(ApiPassword);
}

/// <summary>
/// עסקה שהשרת פותח לחלון התשלום (שיטה 3, עסקה מהשרת): הסכום ננעל כאן ולא בדפדפן. Comment = "הזמנה 12345", כדי
/// שההתאמה תמצא את ההזמנה בהיסטוריה; Param2 = הטוקן החד-פעמי של ההזמנה, שחוזר ב-callback; CallbackUrl כולל [ID]
/// (ריק = בלי callback, למשל בפיתוח).
/// </summary>
public sealed record NedarimCreateRequest(
    decimal Amount,
    string FirstName,
    string LastName,
    string Phone,
    string Mail,
    string Street,
    string City,
    string Comment,
    string Param2,
    string CallbackUrl,
    string? CallbackMailError,
    string AjaxId);

/// <summary>תוצאת פתיחת עסקה: מזהה ומפתח לחלון התשלום, או סיבת הכישלון (בלי פרטי לקוח).</summary>
public abstract record NedarimCreateResult
{
    /// <summary>בנאי פרטי: רק המקרים שמוגדרים כאן אפשריים.</summary>
    private NedarimCreateResult() { }

    /// <summary>העסקה נפתחה. TransactionId + Key נשלחים לחלון התשלום.</summary>
    public sealed record Created(string TransactionId, string Key) : NedarimCreateResult;

    /// <summary>לא נפתחה: אין פרטי חיבור, נדרים פלוס לא זמינה, או שדחתה את הבקשה.</summary>
    public sealed record Failed(string Reason) : NedarimCreateResult;
}

/// <summary>
/// שורה מהיסטוריית העסקאות (GetHistoryJson). עסקה בתשלומים היא שורה אחת עם הסכום המלא; עסקה שבוטלה חוזרת עם סכום 0,
/// וזיכוי הוא שורה נפרדת עם סכום שלילי. CallBackId = מה שהשרת שלנו החזיר ב-callback (מספר ההזמנה), ריק אם לא הגיע.
/// TransactionTime = זמן החיוב כפי שנדרים פלוס כותבת אותו (dd/MM/yyyy HH:mm:ss, שעון ישראל); Solek = הסולק (27–31 = ביט,
/// העברה בקליק או מטבע דיגיטלי, שבהם ייתכן שאין מספר אישור).
/// </summary>
public sealed record NedarimHistoryRow(
    long TransactionId,
    decimal Amount,
    int Installments,
    string? Confirmation,
    string? Comments,
    string? CallBackId,
    string? TransactionTime = null,
    int? Solek = null);

/// <summary>גישה לנדרים פלוס מהשרת (D19): פתיחת עסקה לחלון התשלום, והיסטוריית העסקאות להתאמה (T-35).</summary>
public interface INedarimClient
{
    /// <summary>האם יש פרטי חיבור לפתיחת עסקאות.</summary>
    bool CanCreateTransactions { get; }

    /// <summary>האם יש מפתח API לקריאת היסטוריית העסקאות.</summary>
    bool CanReadHistory { get; }

    /// <summary>פותח עסקה בסכום נעול. לא זורק על תקלה בנדרים פלוס: מחזיר Failed.</summary>
    Task<NedarimCreateResult> CreateTransactionAsync(NedarimCreateRequest request, CancellationToken ct);

    /// <summary>
    /// עד max עסקאות שמזהה ההיסטוריה שלהן גדול מ-afterId (null = מההתחלה), לפי הסדר. null כשאי אפשר: אין מפתח API,
    /// נדרים פלוס לא זמינה, או שהמכסה (20 פניות בשעה) נוצלה.
    /// </summary>
    Task<IReadOnlyList<NedarimHistoryRow>?> GetHistoryAsync(long? afterId, int max, CancellationToken ct);
}
