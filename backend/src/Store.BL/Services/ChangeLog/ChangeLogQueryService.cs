using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Products;
using Store.BL.Validation;
using Store.DAL.Repositories;

namespace Store.BL.Services.ChangeLog;

/// <summary>
/// פרמטרי היומן המרכזי (D70): <c>?type=Category&amp;q=ספות&amp;from=2026-12-01&amp;to=2026-12-31&amp;page=1</c>. התאריכים הם
/// ימים בשעון ישראל, היום האחרון כולל.
/// </summary>
public sealed class ChangeLogQueryParameters : PagedQuery
{
    public const int MaxPageSize = 100;

    public string? Type { get; set; }
    public string? Q { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

/// <summary>
/// רשומה ביומן המרכזי. EntityName = שם הפריט ברגע השינוי (במוצרים ישנים יכול להיות null). ItemDeleted = הפריט נמחק מאז
/// (אין לאן לקשר). Changes = מה היה ומה נהיה (במוצרים השדות הם מפתחות באנגלית, כמו בלשונית ההיסטוריה של המוצר).
/// </summary>
public sealed record ChangeLogEntryDto(
    long Id,
    string EntityType,
    int EntityId,
    string? EntityName,
    string Action,
    string ChangedBy,
    DateTime ChangedAt,
    bool ItemDeleted,
    IReadOnlyList<ProductChangeDto> Changes);

/// <summary>בדיקת פרמטרי היומן.</summary>
public sealed class ChangeLogQueryParametersValidator : PagedQueryValidator<ChangeLogQueryParameters>
{
    private static readonly DateOnly MinDate = new(2020, 1, 1);
    private static readonly DateOnly MaxDate = new(2100, 12, 31);

    /// <summary>עד 100 בעמוד; סוג מהרשימה; חיפוש עד 100 תווים; תאריכים בין 2020 ל-2100 ובסדר הנכון.</summary>
    public ChangeLogQueryParametersValidator() : base(ChangeLogQueryParameters.MaxPageSize)
    {
        RuleFor(q => q.From).InclusiveBetween(MinDate, MaxDate).When(q => q.From is not null)
            .WithMessage("תאריך ההתחלה חייב להיות בין 2020 ל-2100.");
        RuleFor(q => q.To).InclusiveBetween(MinDate, MaxDate).When(q => q.To is not null)
            .WithMessage("תאריך הסיום חייב להיות בין 2020 ל-2100.");
        RuleFor(q => q.Type)
            .Must(t => t is null || ChangeLogTypes.All.Contains(t))
            .WithMessage("סוג לא מוכר.");
        RuleFor(q => q.Q).MaximumLength(100).WithMessage("טקסט החיפוש ארוך מדי.");
        RuleFor(q => q.To)
            .Must((q, to) => q.From is null || to is null || to >= q.From)
            .WithMessage("תאריך הסיום מוקדם מתאריך ההתחלה.");
    }
}

/// <summary>היומן המרכזי של ממשק הניהול (R7, D70): כל השינויים, מהחדש לישן.</summary>
public interface IChangeLogQueryService
{
    /// <summary>עמוד של רשומות לפי הסינון. קלט לא תקין זורק ValidationException.</summary>
    Task<PagedResult<ChangeLogEntryDto>> ListAsync(ChangeLogQueryParameters query, CancellationToken ct);
}

/// <summary>מימוש מעל המאגר; התאריכים מומרים מימים בשעון ישראל לטווח UTC.</summary>
public sealed class ChangeLogQueryService(
    IAdminChangeLogRepository changeLog,
    IValidator<ChangeLogQueryParameters> validator) : IChangeLogQueryService
{
    /// <summary>הסינון והדפדוף במסד.</summary>
    public async Task<PagedResult<ChangeLogEntryDto>> ListAsync(ChangeLogQueryParameters query, CancellationToken ct)
    {
        await validator.EnsureValidAsync(query, ct);
        var page = await changeLog.QueryAsync(new ChangeLogFilter(
            query.Type,
            string.IsNullOrWhiteSpace(query.Q) ? null : query.Q.Trim(),
            query.From is { } from ? IsraelTime.StartOfDayUtc(from) : null,
            query.To is { } to ? IsraelTime.StartOfDayUtc(to.AddDays(1)) : null,
            query.Skip,
            query.PageSize), ct);
        return new PagedResult<ChangeLogEntryDto>(
            page.Items.Select(r => new ChangeLogEntryDto(r.Entry.Id, r.Entry.EntityType, r.Entry.EntityId, r.Entry.EntityName,
                r.Entry.Action, r.Entry.ChangedBy, r.Entry.ChangedAt, r.ItemDeleted, ProductHistory.ReadChanges(r.Entry.DiffJson)))
                .ToList(),
            query.Page, query.PageSize, page.Total);
    }
}
