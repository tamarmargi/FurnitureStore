using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Store.BL.Domain;
using Store.BL.Dtos.Payments;
using Store.BL.Results;
using Store.DAL.Entities;
using Store.DAL.External.Nedarim;
using Store.DAL.Repositories;

namespace Store.BL.Services.Payments;

/// <summary>סיכום סבב התאמה: כמה עסקאות של האתר נקלטו עכשיו (לא הגיע עליהן callback), ומאיזה מזהה ממשיכים.</summary>
public sealed record ReconciliationSummary(int Recorded, long? LastId);

/// <summary>
/// התאמה מול היסטוריית העסקאות בנדרים פלוס (T-35, D82): callback נשלח פעם אחת בלבד, ולכן כל חיוב של האתר שלא נקלט
/// נמצא כאן ונרשם (MissingCallback), וההזמנה שלו מסומנת כשולמה אם הכול תואם.
/// </summary>
public interface IPaymentReconciliationService
{
    /// <summary>סבב אחד מהמזהה האחרון שנשמר. בלי מפתח API, או כשנדרים פלוס לא זמינה, לא עושה כלום.</summary>
    Task<ReconciliationSummary> RunAsync(CancellationToken ct);
}

/// <summary>
/// עסקה שייכת לאתר רק כשההערה היא בדיוק "הזמנה 12345" (מה שהאתר שלח כשפתח את העסקה). עסקה עם CallBackId כבר נקלטה
/// ב-callback (השרת החזיר את מספר ההזמנה רק אחרי שמירה), ולכן מדולגת. עסקאות אחרות של המוסד (תרומות, חיובים ידניים),
/// עסקה שבוטלה (סכום 0) וזיכוי (סכום שלילי) מדולגים; עסקה זמנית (בלי מספר אישור, לא בביט או בהעברה) נרשמת לטיפול.
/// בסבב הראשון אין מזהה שמור: הסבב רק מגיע לסוף ההיסטוריה ושומר את המזהה האחרון, בלי לגעת בעסקאות ישנות.
/// </summary>
public sealed partial class PaymentReconciliationService(
    INedarimClient nedarim,
    IPaymentRepository payments,
    IPaymentCallbackService callbacks,
    ILogger<PaymentReconciliationService> logger) : IPaymentReconciliationService
{
    public const string LastIdSetting = "nedarim.history.lastId";
    private const int PageSize = 2000;
    private const int MaxPagesPerRun = 10;

    /// <summary>חיוב שקרה לפני פחות מזה עוד מחכה ל-callback שלו (שנשלח שניות אחרי החיוב).</summary>
    public static readonly TimeSpan CallbackGrace = TimeSpan.FromMinutes(15);

    [GeneratedRegex(@"^הזמנה (\d{1,9})$")]
    private static partial Regex OrderComment();

    /// <summary>
    /// דף אחרי דף (עד 2000 בדף, עד 10 דפים בסבב). המזהה האחרון נשמר רק עד העסקה שטופלה; חיוב שעוד בחלון ההמתנה
    /// ל-callback, או תקלה בטיפול, עוצרים את הסבב, והסבב הבא מתחיל ממנו. בסבב הראשון רק נקבעת נקודת ההתחלה.
    /// </summary>
    public async Task<ReconciliationSummary> RunAsync(CancellationToken ct)
    {
        if (!nedarim.CanReadHistory)
        {
            return new ReconciliationSummary(0, null);
        }

        var saved = await payments.GetSettingAsync(LastIdSetting, ct);
        var baseline = saved is null;
        var lastId = long.TryParse(saved, out var savedId) ? savedId : (long?)null;
        var startId = lastId;
        var recorded = 0;
        var reachedEnd = false;
        for (var page = 0; page < MaxPagesPerRun; page++)
        {
            var rows = await nedarim.GetHistoryAsync(lastId, PageSize, ct);
            if (rows is null)
            {
                break;
            }

            var stopped = false;
            foreach (var row in rows.OrderBy(r => r.TransactionId))
            {
                var outcome = baseline ? false : await ReconcileAsync(row, ct);
                if (outcome is null)
                {
                    stopped = true;
                    break;
                }

                recorded += outcome.Value ? 1 : 0;
                lastId = row.TransactionId;
            }

            if (stopped)
            {
                break;
            }

            if (rows.Count < PageSize)
            {
                reachedEnd = true;
                break;
            }
        }

        // נקודת ההתחלה נשמרת רק כשהסבב הראשון הגיע לסוף ההיסטוריה (גם כשהיא ריקה); אחרת הסבב הבא ממשיך לדלג.
        if (lastId != startId || (baseline && reachedEnd))
        {
            await payments.SaveSettingAsync(LastIdSetting, lastId?.ToString(CultureInfo.InvariantCulture) ?? "",
                PaymentCallbackService.ReconciliationActor, ct);
        }

        if (recorded > 0)
        {
            logger.LogWarning("Reconciliation recorded {Count} payments that had no callback", recorded);
        }

        return new ReconciliationSummary(recorded, lastId);
    }

    /// <summary>
    /// עסקה אחת: true = נרשמה עכשיו; false = אין מה לעשות (לא של האתר, לא חיוב, או כבר נקלטה); null = לעצור כאן (חיוב
    /// שעוד מחכה ל-callback, או תקלה), כדי שהסבב הבא יחזור לעסקה הזו.
    /// </summary>
    private async Task<bool?> ReconcileAsync(NedarimHistoryRow row, CancellationToken ct)
    {
        if (row.Amount <= 0 || !string.IsNullOrWhiteSpace(row.CallBackId) || OrderNumberOf(row) is not { } orderNumber)
        {
            return false;
        }

        var transactionId = row.TransactionId.ToString(CultureInfo.InvariantCulture);
        if (await payments.FindTransactionAsync(transactionId, ct) is not null
            || await payments.HasCallbackPaymentAsync(orderNumber, row.Amount, ct))
        {
            return false;
        }

        var order = await payments.GetOrderPaymentRowAsync(orderNumber, ct);
        var chargedAt = ChargedAtUtc(row.TransactionTime);
        var recent = chargedAt is { } at
            ? DateTime.UtcNow - at < CallbackGrace
            : order is { Status: OrderStatus.PendingPayment } && DateTime.UtcNow - order.CreatedAt < CallbackGrace;
        if (recent)
        {
            return null;
        }

        var raw = JsonSerializer.Serialize(new Dictionary<string, string?>
        {
            ["TransactionId"] = transactionId,
            ["Amount"] = row.Amount.ToString(CultureInfo.InvariantCulture),
            ["Tashloumim"] = row.Installments.ToString(CultureInfo.InvariantCulture),
            ["Confirmation"] = row.Confirmation,
            ["Comments"] = row.Comments,
            ["TransactionTime"] = row.TransactionTime,
        });
        // בביט, בהעברה ובמטבע דיגיטלי (סולק 27–31) אין מספר אישור של חברת אשראי; בכל השאר, בלי אישור = עסקה זמנית.
        var temporary = string.IsNullOrWhiteSpace(row.Confirmation) && row.Solek is not (>= 27 and <= 31);
        var result = await callbacks.HandleAsync(new PaymentNotification(transactionId, null, true, row.Amount, row.Installments,
            null, row.Confirmation, raw, PaymentSource.Reconciliation, orderNumber, temporary), ct);
        return result switch
        {
            PaymentCallbackResult.Busy => null,
            PaymentCallbackResult.AlreadyProcessed => false,
            _ => true,
        };
    }

    /// <summary>מספר ההזמנה מההערה, רק כשהיא בדיוק "הזמנה 12345"; null = לא עסקה של האתר.</summary>
    public static int? OrderNumberOf(NedarimHistoryRow row) =>
        row.Comments is { } comments && OrderComment().Match(comments.Trim()) is { Success: true } match
        && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    /// <summary>זמן החיוב ב-UTC מ-"dd/MM/yyyy HH:mm:ss" (שעון ישראל); null כשאינו בפורמט הזה.</summary>
    public static DateTime? ChargedAtUtc(string? transactionTime) =>
        DateTime.TryParseExact(transactionTime?.Trim(), ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? IsraelTime.ToUtc(local)
            : null;
}
