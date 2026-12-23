using System.Text.Json;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Leads;
using Store.BL.Results;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Leads;

/// <summary>קריאת הפניות בממשק הניהול (F31, D66): רשימה מדופדפת ופנייה מלאה.</summary>
public interface IAdminLeadQueryService
{
    /// <summary>עמוד של פניות, החדשות קודם. קלט לא תקין זורק ValidationException.</summary>
    Task<PagedResult<AdminLeadListItemDto>> ListAsync(AdminLeadQueryParameters query, CancellationToken ct);

    /// <summary>פנייה מלאה, או null.</summary>
    Task<AdminLeadDto?> GetAsync(int id, CancellationToken ct);
}

/// <summary>טיפול בפניות בממשק הניהול (F31, D66): סטטוס (עם היסטוריה), ספאם והערה, ומחיקה. הכול עם RowVersion.</summary>
public interface IAdminLeadCommandService
{
    /// <summary>מעדכן פנייה. שינוי סטטוס נרשם בהיסטוריה עם שם המנהלת. 404; 409 עם המצב העדכני.</summary>
    Task<AdminLeadResult<AdminLeadDto>> UpdateAsync(int id, UpdateLeadRequest request, string actor, CancellationToken ct);

    /// <summary>מוחק פנייה וההיסטוריה שלה (פרטים אישיים שכבר לא צריך). 404; 409. Success = המצב לפני המחיקה.</summary>
    Task<AdminLeadResult<AdminLeadDto>> DeleteAsync(int id, string? rowVersion, CancellationToken ct);
}

/// <summary>מימוש הקריאה מעל ה-Repository.</summary>
public sealed class AdminLeadQueryService(
    IAdminLeadRepository leads,
    IValidator<AdminLeadQueryParameters> validator) : IAdminLeadQueryService
{
    /// <summary>הסינון והדפדוף במסד. חיפוש בספרות = תחילת הטלפון (972+ הופך ל-0), אחרת חלק מהשם.</summary>
    public async Task<PagedResult<AdminLeadListItemDto>> ListAsync(AdminLeadQueryParameters query, CancellationToken ct)
    {
        await validator.EnsureValidAsync(query, ct);
        var (phonePrefix, nameTerm) = ParseSearch(query.Q);
        var page = await leads.QueryAsync(new AdminLeadFilter(
            ParseEnum<LeadStatus>(query.Status),
            ParseEnum<LeadType>(query.Type),
            query.Spam,
            phonePrefix,
            nameTerm,
            query.Skip,
            query.PageSize), ct);
        return new PagedResult<AdminLeadListItemDto>(page.Items.Select(AdminLeadMapping.ToListItem).ToList(), query.Page,
            query.PageSize, page.Total);
    }

    /// <summary>לפי מזהה.</summary>
    public async Task<AdminLeadDto?> GetAsync(int id, CancellationToken ct) =>
        await leads.GetAsync(id, ct) is { } row ? AdminLeadMapping.ToDto(row) : null;

    /// <summary>
    /// טקסט חיפוש: רק ספרות, רווחים, מקפים ו-+ = טלפון (תחילתו, בספרות בלבד); אחרת חלק מהשם, באותיות גדולות. קידומת
    /// בינלאומית (+972 או 00972) הופכת ל-0 רק כשיש אחריה ספרה; קידומת שעוד לא הוקלדה עד הסוף (+9, +97, +972) לא מסננת.
    /// </summary>
    public static (string? PhonePrefix, string? NameTerm) ParseSearch(string? q)
    {
        var text = q?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return (null, null);
        }

        if (!text.All(c => char.IsAsciiDigit(c) || c is ' ' or '-' or '+'))
        {
            return (null, text.ToUpperInvariant());
        }

        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        var international = text.StartsWith('+') || digits.StartsWith("00", StringComparison.Ordinal);
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        if (international)
        {
            if ("972".StartsWith(digits, StringComparison.Ordinal))
            {
                return (null, null);
            }

            if (digits.StartsWith("972", StringComparison.Ordinal))
            {
                digits = "0" + digits[3..];
            }
        }
        else if (digits.Length > 3 && digits.StartsWith("972", StringComparison.Ordinal))
        {
            digits = "0" + digits[3..];
        }

        return (digits.Length == 0 ? null : digits, null);
    }

    /// <summary>ערך מהרשימה (new, inProgress...) לערך ה-enum, או null.</summary>
    private static T? ParseEnum<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) ? parsed : null;
}

/// <summary>מימוש הטיפול. כל שמירה בודקת RowVersion; שמירה שנכשלה נבדקת שוב כדי להחזיר 404 או 409.</summary>
public sealed class AdminLeadCommandService(
    IAdminLeadRepository leads,
    IValidator<UpdateLeadRequest> validator,
    IDashboardCache dashboardCache,
    ILogger<AdminLeadCommandService> logger) : IAdminLeadCommandService
{
    /// <summary>RowVersion חובה. סטטוס שהשתנה מוסיף שורה להיסטוריה; הערה ריקה נשמרת כ-null.</summary>
    public async Task<AdminLeadResult<AdminLeadDto>> UpdateAsync(int id, UpdateLeadRequest request, string actor,
        CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var expected = RequireRowVersion(request.RowVersion);
        leads.ClearTracking();
        var lead = await leads.FindForUpdateAsync(id, ct);
        if (lead is null)
        {
            return new AdminLeadResult<AdminLeadDto>.NotFound();
        }

        if (!lead.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new AdminLeadResult<AdminLeadDto>.Conflict((await LoadAsync(id, ct))!);
        }

        var status = Enum.Parse<LeadStatus>(request.Status!, ignoreCase: true);
        if (status != lead.Status)
        {
            leads.AddHistory(new LeadStatusHistory
            {
                LeadId = id,
                PreviousStatus = lead.Status,
                NewStatus = status,
                ChangedAt = DateTime.UtcNow,
                ChangedBy = actor,
            });
            lead.Status = status;
        }

        lead.IsSpam = request.IsSpam!.Value;
        lead.InternalNote = string.IsNullOrWhiteSpace(request.InternalNote) ? null : request.InternalNote.Trim();
        if (!await leads.TrySaveChangesAsync(ct))
        {
            return await AfterFailedSaveAsync(id, ct);
        }

        dashboardCache.Invalidate();
        logger.LogInformation("Lead {LeadId} updated to {Status}, spam={IsSpam}", id, lead.Status, lead.IsSpam);
        return new AdminLeadResult<AdminLeadDto>.Success((await LoadAsync(id, ct))!);
    }

    /// <summary>RowVersion חובה; ההיסטוריה נמחקת עם הפנייה.</summary>
    public async Task<AdminLeadResult<AdminLeadDto>> DeleteAsync(int id, string? rowVersion, CancellationToken ct)
    {
        var expected = RequireRowVersion(rowVersion);
        leads.ClearTracking();
        var lead = await leads.FindForUpdateAsync(id, ct);
        if (lead is null)
        {
            return new AdminLeadResult<AdminLeadDto>.NotFound();
        }

        if (!lead.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new AdminLeadResult<AdminLeadDto>.Conflict((await LoadAsync(id, ct))!);
        }

        var deleted = (await LoadAsync(id, ct))!;
        leads.Remove(lead);
        if (!await leads.TrySaveChangesAsync(ct))
        {
            return await AfterFailedSaveAsync(id, ct);
        }

        dashboardCache.Invalidate();
        logger.LogInformation("Lead {LeadId} deleted", id);
        return new AdminLeadResult<AdminLeadDto>.Success(deleted);
    }

    /// <summary>אחרי שמירה שנכשלה: נמחקה = 404; השתנתה = 409 עם המצב העדכני.</summary>
    private async Task<AdminLeadResult<AdminLeadDto>> AfterFailedSaveAsync(int id, CancellationToken ct) =>
        await LoadAsync(id, ct) is { } current
            ? new AdminLeadResult<AdminLeadDto>.Conflict(current)
            : new AdminLeadResult<AdminLeadDto>.NotFound();

    /// <summary>הפנייה כפי שהיא במסד עכשיו.</summary>
    private async Task<AdminLeadDto?> LoadAsync(int id, CancellationToken ct) =>
        await leads.GetAsync(id, ct) is { } row ? AdminLeadMapping.ToDto(row) : null;

    /// <summary>RowVersion מהבקשה, או ValidationException כשהוא חסר או לא תקין.</summary>
    private static byte[] RequireRowVersion(string? rowVersion) =>
        RowVersions.Decode(rowVersion)
        ?? throw new Exceptions.ValidationException("RowVersion", "חסר RowVersion תקין. יש לטעון את הפנייה מחדש.");
}

/// <summary>המרת שורות הפניות ל-DTO של הניהול.</summary>
internal static class AdminLeadMapping
{
    /// <summary>שורה ברשימה.</summary>
    public static AdminLeadListItemDto ToListItem(AdminLeadListRow r) =>
        new(r.Id, r.Type.ToString(), r.Status.ToString(), r.Name, r.Phone, r.Email, r.ProductId, r.ProductName,
            r.City, r.MessageStart, r.IsSpam, r.HasNote, r.CreatedAt, r.UpdatedAt, RowVersions.Encode(r.RowVersion));

    /// <summary>פנייה מלאה; הבחירות מה-JSON (ריק כשאין או כשה-JSON לא תקין).</summary>
    public static AdminLeadDto ToDto(AdminLeadRow r) =>
        new(r.Id, r.Type.ToString(), r.Status.ToString(), r.Name, r.Phone, r.Email, r.ProductId, r.ProductName,
            r.ProductSlug, ParseOptions(r.OptionsSnapshot), r.Message, r.City, r.DesiredDimensions, r.ConsentAt, r.IsSpam,
            r.InternalNote, r.CreatedAt, r.UpdatedAt,
            r.History.Select(h => new AdminLeadHistoryDto(h.PreviousStatus?.ToString(), h.NewStatus.ToString(), h.ChangedAt,
                h.ChangedBy)).ToList(),
            RowVersions.Encode(r.RowVersion));

    /// <summary>הבחירות שנשמרו כ-JSON.</summary>
    private static IReadOnlyDictionary<string, string> ParseOptions(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return new Dictionary<string, string>();
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
        }
        catch (JsonException)
        {
            return new Dictionary<string, string>();
        }
    }
}
