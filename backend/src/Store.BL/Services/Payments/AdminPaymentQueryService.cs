using FluentValidation;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.BL.Dtos.Payments;
using Store.BL.Mapping;
using Store.BL.Validation;
using Store.DAL.Repositories;

namespace Store.BL.Services.Payments;

/// <summary>קריאת עסקאות התשלום בממשק הניהול (F34): רשימת התשלומים לטיפול ועסקה אחת.</summary>
public interface IAdminPaymentQueryService
{
    /// <summary>עמוד אחד של עסקאות לטיפול לפי המצב. קלט לא תקין זורק ValidationException.</summary>
    Task<PagedResult<AdminPaymentDto>> ListAsync(AdminPaymentQueryParameters query, CancellationToken ct);

    /// <summary>עסקה אחת, או null אם אין כזו.</summary>
    Task<AdminPaymentDto?> GetAsync(int id, CancellationToken ct);
}

/// <summary>מימוש מעל ה-Repository. הסינון והדפדוף במסד.</summary>
public sealed class AdminPaymentQueryService(
    IAdminPaymentRepository payments,
    IValidator<AdminPaymentQueryParameters> validator) : IAdminPaymentQueryService
{
    /// <summary>בלי state: רק התראות פתוחות, מהחדשה לישנה.</summary>
    public async Task<PagedResult<AdminPaymentDto>> ListAsync(AdminPaymentQueryParameters query, CancellationToken ct)
    {
        await validator.EnsureValidAsync(query, ct);

        var state = query.State?.ToLowerInvariant() switch
        {
            "resolved" => AdminPaymentState.Resolved,
            "all" => AdminPaymentState.All,
            _ => AdminPaymentState.Open,
        };

        var page = await payments.QueryAsync(new AdminPaymentFilter(state, query.Skip, query.PageSize), ct);
        return new PagedResult<AdminPaymentDto>(
            page.Items.Select(AdminOrderMapping.ToPayment).ToList(), query.Page, query.PageSize, page.Total);
    }

    /// <summary>Projection אחד מה-Repository.</summary>
    public async Task<AdminPaymentDto?> GetAsync(int id, CancellationToken ct)
    {
        var row = await payments.GetAsync(id, ct);
        return row is null ? null : AdminOrderMapping.ToPayment(row);
    }
}
