using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Domain;
using Store.BL.Dtos.Common;
using Store.BL.Dtos.Coupons;
using Store.BL.Results;
using Store.BL.Services.ChangeLog;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Coupons;

/// <summary>קריאת הקופונים בממשק הניהול (F32): רשימה מדופדפת וקופון לעריכה.</summary>
public interface IAdminCouponQueryService
{
    /// <summary>עמוד של קופונים, החדשים קודם. קלט לא תקין זורק ValidationException.</summary>
    Task<PagedResult<AdminCouponDto>> ListAsync(AdminCouponQueryParameters query, CancellationToken ct);

    /// <summary>קופון לעריכה, או null.</summary>
    Task<AdminCouponDto?> GetAsync(int id, CancellationToken ct);
}

/// <summary>עריכת קופונים בממשק הניהול (F32, D41): יצירה, עדכון עם RowVersion, ומחיקה של קופון שעוד לא שימש.</summary>
public interface IAdminCouponCommandService
{
    /// <summary>יוצר קופון. 422 כשהקוד תפוס או שהקטגוריה לא קיימת. קלט לא תקין זורק ValidationException.</summary>
    Task<CouponResult<AdminCouponDto>> CreateAsync(SaveCouponRequest request, CancellationToken ct);

    /// <summary>מעדכן קופון. 404; 409 עם המצב העדכני; 422 (קוד תפוס, קטגוריה, מכסה קטנה מהשימוש).</summary>
    Task<CouponResult<AdminCouponDto>> UpdateAsync(int id, SaveCouponRequest request, CancellationToken ct);

    /// <summary>
    /// מוחק קופון שאף הזמנה לא השתמשה בו; קופון שכבר שימש = 422 (משביתים אותו). 404; 409. Success = המצב לפני המחיקה.
    /// </summary>
    Task<CouponResult<AdminCouponDto>> DeleteAsync(int id, string? rowVersion, CancellationToken ct);
}

/// <summary>מימוש הקריאה מעל ה-Repository.</summary>
public sealed class AdminCouponQueryService(
    ICouponRepository coupons,
    IValidator<AdminCouponQueryParameters> validator) : IAdminCouponQueryService
{
    /// <summary>הסינון והדפדוף במסד.</summary>
    public async Task<PagedResult<AdminCouponDto>> ListAsync(AdminCouponQueryParameters query, CancellationToken ct)
    {
        await validator.EnsureValidAsync(query, ct);
        var now = DateTime.UtcNow;
        var page = await coupons.QueryAsync(new AdminCouponFilter(
            string.IsNullOrWhiteSpace(query.Q) ? null : CouponRules.NormalizeCode(query.Q),
            query.State?.ToLowerInvariant() switch { "active" => true, "inactive" => false, _ => null },
            now,
            query.Skip,
            query.PageSize), ct);
        return new PagedResult<AdminCouponDto>(page.Items.Select(r => AdminCouponMapping.ToDto(r, now)).ToList(), query.Page,
            query.PageSize, page.Total);
    }

    /// <summary>לפי מזהה.</summary>
    public async Task<AdminCouponDto?> GetAsync(int id, CancellationToken ct) =>
        await coupons.GetAsync(id, ct) is { } row ? AdminCouponMapping.ToDto(row, DateTime.UtcNow) : null;
}

/// <summary>מימוש העריכה. כל שמירה בודקת RowVersion; שמירה שנכשלה נבדקת שוב כדי להחזיר 404, 409 או 422.</summary>
public sealed class AdminCouponCommandService(
    ICouponRepository coupons,
    IAdminCategoryRepository categories,
    IValidator<SaveCouponRequest> validator,
    IChangeRecorder changeRecorder,
    ILogger<AdminCouponCommandService> logger) : IAdminCouponCommandService
{
    private const string CodeTakenMessage = "כבר יש קופון עם הקוד הזה.";

    /// <summary>קוד פנוי וקטגוריה קיימת, ואז שמירה.</summary>
    public async Task<CouponResult<AdminCouponDto>> CreateAsync(SaveCouponRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        if (await CheckAsync(request, null, ct) is { } invalid)
        {
            return invalid;
        }

        var coupon = new Coupon { CreatedAt = DateTime.UtcNow };
        Apply(coupon, request);
        coupons.Add(coupon);
        if (!await coupons.TrySaveChangesAsync(ct))
        {
            return new CouponResult<AdminCouponDto>.Invalid(nameof(request.Code), CodeTakenMessage);
        }

        logger.LogInformation("Coupon {CouponId} created", coupon.Id);
        var created = (await LoadAsync(coupon.Id, ct))!;
        await RecordAsync(created.Id, created.Code, ChangeLogActions.Created, null, created, ct);
        return new CouponResult<AdminCouponDto>.Success(created);
    }

    /// <summary>RowVersion חובה. המכסה לא קטנה ממספר השימושים עד עכשיו.</summary>
    public async Task<CouponResult<AdminCouponDto>> UpdateAsync(int id, SaveCouponRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var expected = RequireRowVersion(request.RowVersion);
        coupons.ClearTracking();
        var coupon = await coupons.FindForUpdateAsync(id, ct);
        if (coupon is null)
        {
            return new CouponResult<AdminCouponDto>.NotFound();
        }

        if (!coupon.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new CouponResult<AdminCouponDto>.Conflict((await LoadAsync(id, ct))!);
        }

        if (await CheckAsync(request, id, ct) is { } invalid)
        {
            return invalid;
        }

        if (request.UsageLimit is { } limit && limit < coupon.UsedCount)
        {
            return new CouponResult<AdminCouponDto>.Invalid(nameof(request.UsageLimit),
                $"הקופון כבר שימש {coupon.UsedCount} פעמים. המכסה לא יכולה להיות קטנה מזה.");
        }

        var before = await LoadAsync(id, ct);
        Apply(coupon, request);
        if (!await coupons.TrySaveChangesAsync(ct))
        {
            return await AfterFailedSaveAsync(id, expected, ct);
        }

        logger.LogInformation("Coupon {CouponId} updated", id);
        var updated = (await LoadAsync(id, ct))!;
        await RecordAsync(id, updated.Code, ChangeLogActions.Updated, before, updated, ct);
        return new CouponResult<AdminCouponDto>.Success(updated);
    }

    /// <summary>רק קופון שאף הזמנה לא השתמשה בו; סלים שבחרו בו מאבדים אותו.</summary>
    public async Task<CouponResult<AdminCouponDto>> DeleteAsync(int id, string? rowVersion, CancellationToken ct)
    {
        var expected = RequireRowVersion(rowVersion);
        coupons.ClearTracking();
        var coupon = await coupons.FindForUpdateAsync(id, ct);
        if (coupon is null)
        {
            return new CouponResult<AdminCouponDto>.NotFound();
        }

        if (!coupon.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new CouponResult<AdminCouponDto>.Conflict((await LoadAsync(id, ct))!);
        }

        if (await coupons.CountOrdersAsync(id, ct) > 0)
        {
            return new CouponResult<AdminCouponDto>.Invalid("id", "הקופון כבר שימש בהזמנות, ולכן אפשר רק להשבית אותו.");
        }

        var deleted = (await LoadAsync(id, ct))!;
        changeRecorder.Record(ChangeLogTypes.Coupon, id, deleted.Code, ChangeLogActions.Deleted,
            FieldChanges.Between(Describe(deleted), null));
        coupons.Remove(coupon);
        if (!await coupons.TrySaveChangesAsync(ct))
        {
            return await AfterFailedSaveAsync(id, expected, ct);
        }

        logger.LogInformation("Coupon {CouponId} deleted", id);
        return new CouponResult<AdminCouponDto>.Success(deleted);
    }

    /// <summary>קוד שלא תפוס בקופון אחר, וקטגוריה קיימת. null = תקין.</summary>
    private async Task<CouponResult<AdminCouponDto>.Invalid?> CheckAsync(SaveCouponRequest request, int? id, CancellationToken ct)
    {
        if (await coupons.FindByCodeAsync(CouponRules.NormalizeCode(request.Code), ct) is { } existing && existing.Id != id)
        {
            return new(nameof(request.Code), CodeTakenMessage);
        }

        if (request.CategoryId is { } categoryId && (await categories.ListAsync(ct)).All(c => c.Id != categoryId))
        {
            return new(nameof(request.CategoryId), "הקטגוריה לא נמצאה.");
        }

        return null;
    }

    /// <summary>
    /// אחרי שמירה שנכשלה: נמחק = 404; השתנה (למשל לקוח השתמש בקופון באותו רגע) = 409 עם המצב העדכני; אחרת הקוד נתפס.
    /// </summary>
    private async Task<CouponResult<AdminCouponDto>> AfterFailedSaveAsync(int id, byte[] expected, CancellationToken ct)
    {
        var current = await LoadAsync(id, ct);
        if (current is null)
        {
            return new CouponResult<AdminCouponDto>.NotFound();
        }

        return RowVersions.Decode(current.RowVersion)!.AsSpan().SequenceEqual(expected)
            ? new CouponResult<AdminCouponDto>.Invalid(nameof(SaveCouponRequest.Code), CodeTakenMessage)
            : new CouponResult<AdminCouponDto>.Conflict(current);
    }

    /// <summary>
    /// רושם ביומן יצירה או עדכון שכבר נשמרו (D70): המזהה וקטגוריית הקופון ידועים רק אחרי השמירה, ולכן הרשומה נשמרת מיד
    /// אחריה.
    /// </summary>
    private async Task RecordAsync(int id, string code, string action, AdminCouponDto? before, AdminCouponDto after,
        CancellationToken ct)
    {
        changeRecorder.Record(ChangeLogTypes.Coupon, id, code, action,
            FieldChanges.Between(before is null ? null : Describe(before), Describe(after)));
        await changeRecorder.SaveAsync(ct);
    }

    /// <summary>הקופון כפי שהיומן מציג אותו (D70).</summary>
    private static IReadOnlyList<(string Label, string? Value)> Describe(AdminCouponDto c) =>
    [
        ("קוד", c.Code),
        ("סוג", c.Type == nameof(CouponType.Percent) ? "אחוז הנחה" : "סכום קבוע"),
        ("ערך", FieldChanges.Number(c.Value)),
        ("הזמנה מינימלית", FieldChanges.Number(c.MinOrderAmount)),
        ("חל על", c.CategoryName ?? "כל החנות"),
        ("מתאריך", FieldChanges.Date(c.ValidFrom)),
        ("עד תאריך", FieldChanges.Date(c.ValidTo)),
        ("מספר שימושים מרבי", c.UsageLimit?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("פעיל", FieldChanges.YesNo(c.IsActive)),
    ];

    /// <summary>הקופון כפי שהוא במסד עכשיו.</summary>
    private async Task<AdminCouponDto?> LoadAsync(int id, CancellationToken ct) =>
        await coupons.GetAsync(id, ct) is { } row ? AdminCouponMapping.ToDto(row, DateTime.UtcNow) : null;

    /// <summary>מעתיק את הטופס לקופון. התאריכים: ימים בשעון ישראל, נשמרים כטווח UTC (סוף היום האחרון כולל).</summary>
    private static void Apply(Coupon coupon, SaveCouponRequest request)
    {
        var (from, to) = CouponRules.ToUtcRange(request.ValidFrom, request.ValidTo);
        coupon.Code = CouponRules.NormalizeCode(request.Code);
        coupon.NormalizedCode = coupon.Code;
        coupon.Type = SaveCouponRequestValidator.ParseType(request.Type)!.Value;
        coupon.Value = request.Value!.Value;
        coupon.MinOrderAmount = request.MinOrderAmount;
        coupon.CategoryId = request.CategoryId;
        coupon.ValidFrom = from;
        coupon.ValidTo = to;
        coupon.UsageLimit = request.UsageLimit;
        coupon.IsActive = request.IsActive ?? true;
        coupon.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>RowVersion חובה בעדכון ובמחיקה. חסר או לא תקין = ValidationException.</summary>
    private static byte[] RequireRowVersion(string? rowVersion) =>
        RowVersions.Decode(rowVersion)
        ?? throw new Exceptions.ValidationException("RowVersion", "חסר RowVersion תקין. יש לטעון את הקופון מחדש.");
}

/// <summary>המרת שורת קופון ל-DTO של הניהול.</summary>
internal static class AdminCouponMapping
{
    /// <summary>הימים בשעון ישראל, והמצב לפי השעה עכשיו.</summary>
    public static AdminCouponDto ToDto(AdminCouponListRow r, DateTime nowUtc)
    {
        var (from, to) = CouponRules.ToIsraelDays(r.ValidFrom, r.ValidTo);
        var row = new CouponRow(r.Id, r.Code, r.Type, r.Value, r.MinOrderAmount, r.CategoryId, r.ValidFrom, r.ValidTo,
            r.UsageLimit, r.UsedCount, r.IsActive);
        var state = CouponRules.Availability(row, nowUtc) switch
        {
            null => "Active",
            CouponRules.NotStarted => "Scheduled",
            CouponRules.Expired => "Expired",
            CouponRules.Exhausted => "Exhausted",
            _ => "Inactive",
        };
        return new AdminCouponDto(r.Id, r.Code, r.Type.ToString(), r.Value, r.MinOrderAmount, r.CategoryId, r.CategoryName, from,
            to, r.UsageLimit, r.UsedCount, r.IsActive, state, r.OrderCount, r.UpdatedAt, RowVersions.Encode(r.RowVersion));
    }
}
