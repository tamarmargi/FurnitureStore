using FluentValidation;
using Microsoft.Extensions.Options;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Orders;
using Store.BL.Mapping;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Orders;

/// <summary>קריאת הזמנות בממשק הניהול (F29): רשימה, פרטים והיסטוריה.</summary>
public interface IAdminOrderQueryService
{
    /// <summary>עמוד אחד של הזמנות לפי הסינון, החיפוש והמיון. קלט לא תקין זורק ValidationException.</summary>
    Task<PagedResult<AdminOrderListItemDto>> ListAsync(AdminOrderQueryParameters query, CancellationToken ct);

    /// <summary>פרטי הזמנה, או null אם אין כזו.</summary>
    Task<AdminOrderDetailsDto?> GetAsync(int id, CancellationToken ct);

    /// <summary>היסטוריית הסטטוסים מהישנה לחדשה (R7), או null אם אין הזמנה כזו.</summary>
    Task<IReadOnlyList<OrderHistoryEntryDto>?> GetHistoryAsync(int id, CancellationToken ct);

    /// <summary>חלונות השעות לתיאום הובלה, מההגדרות.</summary>
    DeliveryWindowsDto GetDeliveryWindows();
}

/// <summary>מימוש מעל ה-Repository. כל הסינון והדפדוף במסד.</summary>
public sealed class AdminOrderQueryService(
    IAdminOrderRepository orders,
    IValidator<AdminOrderQueryParameters> validator,
    IOptions<StoreOptions> storeOptions) : IAdminOrderQueryService
{
    /// <summary>
    /// בלי סטטוס: רק הזמנות לטיפול (שולמה עד תואמה הובלה). התאריכים לפי שעון ישראל, "עד" כולל את כל היום. חיפוש
    /// בספרות (אפשר עם מקפים ורווחים) = מספר הזמנה או תחילת טלפון; אחרת כל מילה = תחילת שם פרטי או משפחה.
    /// </summary>
    public async Task<PagedResult<AdminOrderListItemDto>> ListAsync(AdminOrderQueryParameters query, CancellationToken ct)
    {
        await validator.EnsureValidAsync(query, ct);

        var page = await orders.QueryAsync(ToFilter(query), ct);
        return new PagedResult<AdminOrderListItemDto>(
            page.Items.Select(AdminOrderMapping.ToListItem).ToList(), query.Page, query.PageSize, page.Total);
    }

    /// <summary>Projection אחד מה-Repository.</summary>
    public async Task<AdminOrderDetailsDto?> GetAsync(int id, CancellationToken ct)
    {
        var row = await orders.GetDetailsAsync(id, ct);
        return row is null ? null : AdminOrderMapping.ToDetails(row);
    }

    /// <summary>מה-Repository, בסדר כרונולוגי.</summary>
    public async Task<IReadOnlyList<OrderHistoryEntryDto>?> GetHistoryAsync(int id, CancellationToken ct)
    {
        var rows = await orders.GetHistoryAsync(id, ct);
        return rows?.Select(AdminOrderMapping.ToHistoryEntry).ToList();
    }

    /// <summary>הרשימה הקבועה מ-Store:DeliveryWindows.</summary>
    public DeliveryWindowsDto GetDeliveryWindows() => new(storeOptions.Value.DeliveryWindows);

    /// <summary>
    /// מתרגם את פרמטרי הבקשה (שכבר נבדקו) לסינון של ה-Repository. חיפוש בלי סטטוס עובר על כל הסטטוסים, כדי שמספר הזמנה
    /// או טלפון ימצאו גם הזמנה שממתינה לתשלום או שבוטלה.
    /// </summary>
    public static AdminOrderFilter ToFilter(AdminOrderQueryParameters query)
    {
        IReadOnlyCollection<OrderStatus> statuses = query.Status.Any(s => s.Equals(AdminOrderQueryParametersValidator.AllStatuses, StringComparison.OrdinalIgnoreCase))
            ? []
            : query.Status.Count == 0
                ? string.IsNullOrWhiteSpace(query.Q) ? OrderStatusTransitions.Active : []
                : query.Status.Select(s => OrderStatusTransitions.Parse(s)!.Value).Distinct().ToList();

        var sort = query.Sort?.ToLowerInvariant() switch
        {
            "ordernumber" => AdminOrderSort.OrderNumber,
            "total" => AdminOrderSort.Total,
            "deliverydate" => AdminOrderSort.DeliveryDate,
            _ => AdminOrderSort.CreatedAt,
        };
        var descending = query.Dir is null
            ? sort != AdminOrderSort.DeliveryDate
            : query.Dir.Equals("desc", StringComparison.OrdinalIgnoreCase);

        var (digits, nameTerms) = ParseSearch(query.Q);

        return new AdminOrderFilter
        {
            Statuses = statuses,
            CreatedFromUtc = query.From is { } from ? IsraelTime.StartOfDayUtc(from) : null,
            CreatedBeforeUtc = query.To is { } to ? IsraelTime.StartOfDayUtc(to.AddDays(1)) : null,
            Digits = digits,
            NameTerms = nameTerms,
            Sort = sort,
            Descending = descending,
            Skip = query.Skip,
            Take = query.PageSize,
        };
    }

    /// <summary>
    /// "050-123 45" = ספרות בלבד (מספר הזמנה או טלפון); "+972" מוחלף ב-0 כמו בשמירת הטלפון. טקסט מעורב ("רחל 050"):
    /// מילה של ספרות = ספרות, ושאר המילים = מילים של שם.
    /// </summary>
    private static (string? Digits, IReadOnlyList<string> NameTerms) ParseSearch(string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return (null, []);
        }

        var compact = new string(q.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        if (compact.StartsWith("+972", StringComparison.Ordinal))
        {
            compact = "0" + compact[4..];
        }

        if (compact.Length > 0 && compact.All(char.IsAsciiDigit))
        {
            return (compact, []);
        }

        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var digitWords = words.Where(IsDigits).Select(w => w.Replace("-", "", StringComparison.Ordinal)).ToList();
        var terms = words.Where(w => !IsDigits(w)).Distinct().Take(5).ToList();
        return (digitWords.Count > 0 ? string.Concat(digitWords) : null, terms);

        /// <summary>מילה של ספרות בלבד (אפשר עם מקפים), למשל חלק ממספר טלפון.</summary>
        static bool IsDigits(string word) =>
            word.Any(char.IsAsciiDigit) && word.All(c => char.IsAsciiDigit(c) || c == '-');
    }
}
