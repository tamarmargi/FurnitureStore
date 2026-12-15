using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Orders;
using Store.BL.Dtos.Payments;
using Store.BL.Mapping;
using Store.BL.Results;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Payments;

/// <summary>עדכון עסקאות בממשק הניהול: סגירת התראה (F34).</summary>
public interface IAdminPaymentCommandService
{
    /// <summary>
    /// מסמן שההתראה על העסקה טופלה, עם מי, מתי והערה רשות. קלט לא תקין זורק ValidationException.
    /// </summary>
    Task<ResolvePaymentResult> ResolveAsync(int id, ResolvePaymentRequest request, string actor, CancellationToken ct);
}

/// <summary>מימוש עם RowVersion: עדכון מתחרה (מנהלת אחרת או callback נוסף לאותה עסקה) מחזיר את המצב העדכני.</summary>
public sealed class AdminPaymentCommandService(
    IAdminPaymentRepository payments,
    IDashboardCache dashboardCache,
    IValidator<ResolvePaymentRequest> validator,
    ILogger<AdminPaymentCommandService> logger) : IAdminPaymentCommandService
{
    /// <summary>
    /// RowVersion ישן: 409 עם המצב העדכני. עסקה תקינה או התראה שכבר נסגרה: 422. הסגירה לא משנה את ההזמנה ולא את
    /// הכסף; ההחזר עצמו נעשה בנדרים פלוס, וההערה מתעדת אותו. אחרי השמירה לוח הבקרה מתרענן.
    /// </summary>
    public async Task<ResolvePaymentResult> ResolveAsync(int id, ResolvePaymentRequest request, string actor,
        CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var rowVersion = RowVersions.Decode(request.RowVersion)!;

        var payment = await payments.FindForUpdateAsync(id, ct);
        if (payment is null)
        {
            return new ResolvePaymentResult.NotFound();
        }

        if (!payment.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return await ConflictAsync(id, ct);
        }

        if (payment.AttentionReason == PaymentAttentionReason.None)
        {
            return new ResolvePaymentResult.NothingToResolve("העסקה תקינה, ואין בה מה לטפל.");
        }

        if (payment.ResolvedAt is not null)
        {
            return new ResolvePaymentResult.NothingToResolve("ההתראה על העסקה כבר סומנה כמטופלת.");
        }

        payment.ResolvedAt = DateTime.UtcNow;
        payment.ResolvedBy = actor;
        payment.ResolutionNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        if (!await payments.TrySaveChangesAsync(ct))
        {
            return await ConflictAsync(id, ct);
        }

        dashboardCache.Invalidate();
        logger.LogInformation("Payment {PaymentId} ({Reason}) marked as resolved", payment.Id, payment.AttentionReason);

        var updated = await payments.GetAsync(id, ct);
        return new ResolvePaymentResult.Success(AdminOrderMapping.ToPayment(updated!));
    }

    /// <summary>409 עם המצב העדכני, או 404 אם העסקה נמחקה בינתיים.</summary>
    private async Task<ResolvePaymentResult> ConflictAsync(int id, CancellationToken ct)
    {
        var current = await payments.GetAsync(id, ct);
        return current is null
            ? new ResolvePaymentResult.NotFound()
            : new ResolvePaymentResult.Conflict(AdminOrderMapping.ToPayment(current));
    }
}
