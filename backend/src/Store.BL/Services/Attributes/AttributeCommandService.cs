using System.Data;
using FluentValidation;
using Microsoft.Extensions.Logging;
using Store.BL.Caching;
using Store.BL.Domain;
using Store.BL.Dtos.Attributes;
using Store.BL.Results;
using Store.BL.Services.ChangeLog;
using Store.BL.Validation;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Attributes;

/// <summary>עריכת ספריית המאפיינים (F03, F07, F27, D37): יצירה, עדכון עם הערכים, ומחיקה.</summary>
public interface IAttributeCommandService
{
    /// <summary>יוצר מאפיין עם הערכים שלו. 422 כשהקוד תפוס. קלט לא תקין זורק ValidationException.</summary>
    Task<AttributeResult<AdminAttributeDto>> CreateAsync(SaveAttributeRequest request, CancellationToken ct);

    /// <summary>
    /// מעדכן מאפיין ואת כל הערכים שלו. 404; 409 עם המצב העדכני; 422 כשהסוג נעול, ערך בשימוש נמחק, או שהסוג לא מתאים
    /// לשיוך קיים (מסנן או וריאציה).
    /// </summary>
    Task<AttributeResult<AdminAttributeDto>> UpdateAsync(int id, SaveAttributeRequest request, CancellationToken ct);

    /// <summary>מוחק מאפיין שאף מוצר לא משתמש בו (השיוכים לקטגוריות נמחקים איתו). 404, 409 או 422.</summary>
    Task<AttributeResult<AdminAttributeDto>> DeleteAsync(int id, string? rowVersion, CancellationToken ct);
}

/// <summary>
/// מימוש בטרנזקציה Serializable לכל פעולה, כדי שהבדיקה "אין מוצרים שמשתמשים בערך" תהיה נכונה עד השמירה. ה-Cache של
/// הקטלוג (מסננים) מתנקה אחרי הצלחה.
/// </summary>
public sealed class AttributeCommandService(
    IAdminAttributeRepository attributes,
    ITransactionRunner transactions,
    ICatalogCache catalogCache,
    IValidator<SaveAttributeRequest> validator,
    IChangeRecorder changeRecorder,
    ILogger<AttributeCommandService> logger) : IAttributeCommandService
{
    /// <summary>השמירה נכשלה (RowVersion, או קוד או שם ערך שנתפסו באותו רגע): מבטל את הטרנזקציה.</summary>
    private sealed class SaveFailedException : Exception;

    /// <summary>
    /// בלי קוד: נשמר קודם עם קוד זמני, ואז מקבל "a" ואחריו המזהה (למשל a12), באותה טרנזקציה. הקוד לא משתנה אחר כך,
    /// כי הוא מופיע בכתובות הסינון באתר.
    /// </summary>
    public async Task<AttributeResult<AdminAttributeDto>> CreateAsync(SaveAttributeRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var code = string.IsNullOrWhiteSpace(request.Code) ? null : request.Code.Trim();

        var result = await RunAsync<AttributeResult<AdminAttributeDto>>(async token =>
        {
            if (code is not null && await attributes.CodeExistsAsync(code, token))
            {
                return new AttributeResult<AdminAttributeDto>.Invalid("Code", "כבר יש מאפיין עם הקוד הזה.");
            }

            var attribute = new CatalogAttribute { Code = code ?? $"tmp-{Guid.NewGuid():N}" };
            ApplyFields(attribute, request);
            attribute.IsActive = request.IsActive ?? true;
            foreach (var (option, index) in (request.Options ?? []).Select((o, i) => (o, i)))
            {
                attribute.Options.Add(NewOption(option, index));
            }

            attributes.Add(attribute);
            await SaveOrAbortAsync(token);
            if (code is null)
            {
                attribute.Code = $"a{attribute.Id}";
            }

            // The id (and the generated code) are known only now: the log entry joins the second save, same transaction.
            changeRecorder.Record(ChangeLogTypes.Attribute, attribute.Id, attribute.Name, ChangeLogActions.Created,
                FieldChanges.Between(null, Describe(AttributeQueryService.ToDetails(attribute, new Dictionary<int, int>(), 0, []))));
            await SaveOrAbortAsync(token);
            // After the last save, so the row version sent back is the current one.
            return new AttributeResult<AdminAttributeDto>.Success(
                AttributeQueryService.ToDetails(attribute, new Dictionary<int, int>(), 0, []));
        }, ct);

        if (result is null)
        {
            return new AttributeResult<AdminAttributeDto>.Invalid("Code", "כבר יש מאפיין עם הקוד הזה, או שני ערכים באותו שם.");
        }

        if (result is AttributeResult<AdminAttributeDto>.Success s)
        {
            logger.LogInformation("Attribute {AttributeId} created", s.Value.Id);
        }

        return result;
    }

    /// <summary>
    /// סוג: חופשי כשאף מוצר לא משתמש במאפיין; אחרת רק מבחירה אחת לכמה ערכים (D37). ערכים: לפי Id; ערך שלא נשלח נמחק רק
    /// אם אף מוצר לא משתמש בו (אחרת מסתירים אותו). השיוכים הקיימים חייבים להתאים לסוג החדש.
    /// </summary>
    public async Task<AttributeResult<AdminAttributeDto>> UpdateAsync(int id, SaveAttributeRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var expected = RequireRowVersion(request.RowVersion);
        var newType = AttributeRules.ParseType(request.DataType)!.Value;

        var result = await RunAsync<AttributeResult<AdminAttributeDto>>(async token =>
        {
            var attribute = await attributes.FindForUpdateAsync(id, token);
            if (attribute is null)
            {
                return new AttributeResult<AdminAttributeDto>.NotFound();
            }

            var optionUsage = await attributes.CountOptionUsageAsync(id, token);
            var productCount = await attributes.CountProductUsageAsync(id, token);
            var linked = await attributes.GetCategoriesAsync(id, token);
            if (!attribute.RowVersion.AsSpan().SequenceEqual(expected))
            {
                return new AttributeResult<AdminAttributeDto>.Conflict(
                    AttributeQueryService.ToDetails(attribute, optionUsage, productCount, linked));
            }

            if (attribute.DataType != newType)
            {
                if (productCount > 0 && !(attribute.DataType == AttributeDataType.Option && newType == AttributeDataType.MultiOption))
                {
                    return new AttributeResult<AdminAttributeDto>.Invalid("DataType",
                        $"{productCount} מוצרים כבר משתמשים במאפיין, ולכן אי אפשר לשנות את הסוג שלו.");
                }

                // לפי הנתונים בפועל ולא רק לפי השיוכים: שיוך אפשר להסיר, אבל וריאציות קיימות נשארות (D17).
                if (!AttributeRules.CanAffectPrice(newType) && await attributes.HasPriceUsageAsync(id, null, token))
                {
                    return new AttributeResult<AdminAttributeDto>.Invalid("DataType",
                        "יש מוצרים שהמאפיין יוצר בהם וריאציות או תוספות מחיר, וזה אפשרי רק לבחירה של ערך אחד מרשימה.");
                }

                var bindings = await attributes.GetBindingsOfAttributeForUpdateAsync(id, token);
                if (bindings.Any(b => b.IsFilter) && !AttributeRules.CanFilter(newType))
                {
                    return new AttributeResult<AdminAttributeDto>.Invalid("DataType",
                        "המאפיין מסומן כמסנן בקטגוריה, וטקסט חופשי לא יכול להיות מסנן. יש לבטל את המסנן קודם.");
                }

                if (bindings.Any(b => b.Usage != AttributeUsage.Info) && !AttributeRules.CanAffectPrice(newType))
                {
                    return new AttributeResult<AdminAttributeDto>.Invalid("DataType",
                        "המאפיין משפיע על מחיר בקטגוריה, וזה אפשרי רק לבחירה של ערך אחד מרשימה.");
                }
            }

            var before = Describe(AttributeQueryService.ToDetails(attribute, optionUsage, productCount, linked));
            var renamed = new Dictionary<AttributeOption, string>();
            var added = new List<AttributeOption>();
            if (SyncOptions(attribute, request.Options ?? [], optionUsage, renamed, added) is { } invalid)
            {
                return invalid;
            }

            ApplyFields(attribute, request);
            attribute.IsActive = request.IsActive ?? attribute.IsActive;
            // שינוי בערכים בלבד לא נוגע בשורת המאפיין; עדכון הזמן מקדם את ה-RowVersion, כדי ששמירה מתחרה תזוהה.
            attribute.UpdatedAt = DateTime.UtcNow;

            // שני שלבים באותה טרנזקציה, כדי שהאינדקס הייחודי (מאפיין, שם) לא ייכשל באמצע: קודם מחיקות ושמות זמניים,
            // ואחר כך השמות הסופיים והערכים החדשים. כך עובדים גם החלפת שמות (אפור ↔ בז') וערך חדש בשם של ערך שנמחק.
            foreach (var option in renamed.Keys)
            {
                option.Label = $"~{Guid.NewGuid():N}";
            }

            await SaveOrAbortAsync(token);
            foreach (var (option, label) in renamed)
            {
                option.Label = label;
            }

            foreach (var option in added)
            {
                attribute.Options.Add(option);
            }

            changeRecorder.Record(ChangeLogTypes.Attribute, id, attribute.Name, ChangeLogActions.Updated,
                FieldChanges.Between(before, Describe(AttributeQueryService.ToDetails(attribute, optionUsage, productCount, linked))));
            await SaveOrAbortAsync(token);

            var usageAfter = optionUsage.Where(u => attribute.Options.Any(o => o.Id == u.Key))
                .ToDictionary(u => u.Key, u => u.Value);
            return new AttributeResult<AdminAttributeDto>.Success(
                AttributeQueryService.ToDetails(attribute, usageAfter, productCount, linked));
        }, ct);

        return result ?? await AfterFailedSaveAsync(id, expected, ct);
    }

    /// <summary>מאפיין שמוצר משתמש בו לא נמחק (D37): מסתירים אותו (IsActive=false), והוא לא מוצע בטפסים חדשים.</summary>
    public async Task<AttributeResult<AdminAttributeDto>> DeleteAsync(int id, string? rowVersion, CancellationToken ct)
    {
        var expected = RequireRowVersion(rowVersion);

        var result = await RunAsync<AttributeResult<AdminAttributeDto>>(async token =>
        {
            var attribute = await attributes.FindForUpdateAsync(id, token);
            if (attribute is null)
            {
                return new AttributeResult<AdminAttributeDto>.NotFound();
            }

            var productCount = await attributes.CountProductUsageAsync(id, token);
            var linked = await attributes.GetCategoriesAsync(id, token);
            var details = AttributeQueryService.ToDetails(attribute, new Dictionary<int, int>(), productCount, linked);
            if (!attribute.RowVersion.AsSpan().SequenceEqual(expected))
            {
                return new AttributeResult<AdminAttributeDto>.Conflict(details);
            }

            if (productCount > 0)
            {
                return new AttributeResult<AdminAttributeDto>.Invalid("Id",
                    $"{productCount} מוצרים משתמשים במאפיין, ולכן אי אפשר למחוק אותו. אפשר להסתיר אותו במקום.");
            }

            changeRecorder.Record(ChangeLogTypes.Attribute, id, attribute.Name, ChangeLogActions.Deleted,
                FieldChanges.Between(Describe(details), null));
            attributes.Remove(attribute);
            await SaveOrAbortAsync(token);
            return new AttributeResult<AdminAttributeDto>.Success(details);
        }, ct);

        if (result is AttributeResult<AdminAttributeDto>.Success)
        {
            logger.LogInformation("Attribute {AttributeId} deleted", id);
        }

        return result ?? await AfterFailedSaveAsync(id, expected, ct);
    }

    /// <summary>
    /// מתאים את הערכים לבקשה: ערך עם Id מתעדכן, ערך בלי Id נוסף, וערך שלא נשלח נמחק. Id שלא שייך למאפיין, או מחיקה של
    /// ערך שמוצר משתמש בו, מחזירים 422. הסדר לפי הרשימה. שמות חדשים לערכים קיימים נאספים ב-renamed, וערכים חדשים
    /// ב-added; שניהם נקבעים בשלב השני של השמירה.
    /// </summary>
    private AttributeResult<AdminAttributeDto>.Invalid? SyncOptions(CatalogAttribute attribute,
        IReadOnlyList<SaveAttributeOptionRequest> requested, IReadOnlyDictionary<int, int> usage,
        Dictionary<AttributeOption, string> renamed, List<AttributeOption> added)
    {
        var existing = attribute.Options.ToDictionary(o => o.Id);
        if (requested.FirstOrDefault(o => o.Id is { } optionId && !existing.ContainsKey(optionId)) is { } unknown)
        {
            return new("Options", $"הערך {unknown.Id} לא שייך למאפיין הזה. יש לטעון אותו מחדש.");
        }

        var keptIds = requested.Where(o => o.Id is not null).Select(o => o.Id!.Value).ToHashSet();
        var removed = attribute.Options.Where(o => !keptIds.Contains(o.Id)).ToList();
        if (removed.FirstOrDefault(o => usage.ContainsKey(o.Id)) is { } used)
        {
            return new("Options",
                $"הערך \"{used.Label}\" בשימוש ב-{usage[used.Id]} מוצרים, ולכן אי אפשר למחוק אותו. אפשר להסתיר אותו במקום.");
        }

        foreach (var option in removed)
        {
            attribute.Options.Remove(option);
            attributes.RemoveOption(option);
        }

        for (var i = 0; i < requested.Count; i++)
        {
            var request = requested[i];
            if (request.Id is { } optionId)
            {
                var option = existing[optionId];
                var label = request.Label!.Trim();
                if (option.Label != label)
                {
                    renamed[option] = label;
                }

                option.HexColor = Trimmed(request.HexColor);
                option.SwatchUrl = Trimmed(request.SwatchUrl);
                option.IsActive = request.IsActive ?? option.IsActive;
                option.SortOrder = i;
            }
            else
            {
                added.Add(NewOption(request, i));
            }
        }

        return null;
    }

    /// <summary>מריץ בטרנזקציה Serializable ומנקה את ה-Cache אחרי הצלחה. null = השמירה נכשלה והטרנזקציה בוטלה.</summary>
    private async Task<T?> RunAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct) where T : class
    {
        try
        {
            var result = await transactions.RunAsync(async token =>
            {
                attributes.ClearTracking();
                return await work(token);
            }, IsolationLevel.Serializable, ct);

            if (result is AttributeResult<AdminAttributeDto>.Success)
            {
                catalogCache.Invalidate();
            }

            return result;
        }
        catch (SaveFailedException)
        {
            attributes.ClearTracking();
            return null;
        }
    }

    /// <summary>שומר, וזורק SaveFailedException כדי לבטל את כל הטרנזקציה.</summary>
    private async Task SaveOrAbortAsync(CancellationToken ct)
    {
        if (!await attributes.TrySaveChangesAsync(ct))
        {
            throw new SaveFailedException();
        }
    }

    /// <summary>אחרי שמירה שנכשלה: השתנה = 409 עם המצב העדכני; נמחק = 404; אחרת שם ערך שנתפס באותו רגע (422).</summary>
    private async Task<AttributeResult<AdminAttributeDto>> AfterFailedSaveAsync(int id, byte[] expected, CancellationToken ct)
    {
        var current = await attributes.GetAsync(id, ct);
        if (current is null)
        {
            return new AttributeResult<AdminAttributeDto>.NotFound();
        }

        if (!current.RowVersion.AsSpan().SequenceEqual(expected))
        {
            return new AttributeResult<AdminAttributeDto>.Conflict(AttributeQueryService.ToDetails(current,
                await attributes.CountOptionUsageAsync(id, ct), await attributes.CountProductUsageAsync(id, ct),
                await attributes.GetCategoriesAsync(id, ct)));
        }

        return new AttributeResult<AdminAttributeDto>.Invalid("Options", "כבר יש ערך באותו שם במאפיין הזה.");
    }

    /// <summary>שם, סוג ויחידה (רק למספר). ההסתרה נקבעת בנפרד ביצירה ובעדכון.</summary>
    private static void ApplyFields(CatalogAttribute attribute, SaveAttributeRequest request)
    {
        attribute.Name = request.Name!.Trim();
        attribute.DataType = AttributeRules.ParseType(request.DataType)!.Value;
        attribute.Unit = attribute.DataType == AttributeDataType.Number ? Trimmed(request.Unit) : null;
    }

    /// <summary>ערך חדש במקום index ברשימה.</summary>
    private static AttributeOption NewOption(SaveAttributeOptionRequest request, int index) => new()
    {
        Label = request.Label!.Trim(),
        HexColor = Trimmed(request.HexColor),
        SwatchUrl = Trimmed(request.SwatchUrl),
        IsActive = request.IsActive ?? true,
        SortOrder = index,
    };

    /// <summary>טקסט בלי רווחים מסביב, או null כשהוא ריק.</summary>
    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>RowVersion תקין, או ValidationException (400).</summary>
    private static byte[] RequireRowVersion(string? rowVersion) =>
        RowVersions.Decode(rowVersion) ??
        throw new Exceptions.ValidationException("RowVersion", "חסר RowVersion תקין. יש לטעון מחדש.");

    /// <summary>
    /// המאפיין כפי שהיומן מציג אותו (D70): השדות, רשימת הערכים לפי הסדר, ושורה לכל ערך עם הצבע או התמונה ואם הוא מוסתר.
    /// </summary>
    private static IReadOnlyList<(string Label, string? Value)> Describe(AdminAttributeDto a)
    {
        var fields = new List<(string Label, string? Value)>
        {
            ("שם", a.Name),
            ("קוד", a.Code),
            ("סוג", a.DataType switch
            {
                nameof(AttributeDataType.Option) => "בחירה מרשימה",
                nameof(AttributeDataType.MultiOption) => "כמה ערכים מרשימה",
                nameof(AttributeDataType.Number) => "מספר",
                nameof(AttributeDataType.Boolean) => "כן/לא",
                _ => "טקסט חופשי",
            }),
            ("יחידה", a.Unit),
            ("פעיל", FieldChanges.YesNo(a.IsActive)),
            ("ערכים", string.Join(", ", a.Options.Select(o => o.Label))),
        };
        foreach (var o in a.Options)
        {
            var look = o.HexColor is { } hex ? $"צבע {hex}" : o.SwatchUrl is not null ? "תמונת בד" : "בלי צבע";
            fields.Add(($"ערך \"{o.Label}\"", o.IsActive ? look : $"{look} (מוסתר)"));
        }

        return fields;
    }
}
