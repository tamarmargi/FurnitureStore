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

/// <summary>שמירת המאפיינים של קטגוריה (F27, D37): חובה, מסנן, שימוש (מידע, וריאציה, אפשרות מחיר), מפרט וסדר.</summary>
public interface ICategoryAttributeCommandService
{
    /// <summary>
    /// מחליף את כל המאפיינים של הקטגוריה ברשימה החדשה. 404; 409 עם המצב העדכני; 422 כשמאפיין עובר בירושה מאב, לא קיים,
    /// או לא מתאים לסוג (מסנן לטקסט, וריאציה למאפיין שאינו בחירה אחת). קלט לא תקין זורק ValidationException.
    /// </summary>
    Task<AttributeResult<CategoryAttributesDto>> UpdateAsync(int categoryId, UpdateCategoryAttributesRequest request,
        CancellationToken ct);
}

/// <summary>מימוש בטרנזקציה Serializable. ה-Cache של הקטלוג (מסננים ו-Facets) מתנקה אחרי הצלחה.</summary>
public sealed class CategoryAttributeCommandService(
    IAdminAttributeRepository attributes,
    IAdminCategoryRepository categories,
    IAttributeQueryService attributeQuery,
    ITransactionRunner transactions,
    ICatalogCache catalogCache,
    IValidator<UpdateCategoryAttributesRequest> validator,
    IChangeRecorder changeRecorder,
    ILogger<CategoryAttributeCommandService> logger) : ICategoryAttributeCommandService
{
    /// <summary>השמירה נכשלה (RowVersion): מבטל את הטרנזקציה.</summary>
    private sealed class SaveFailedException : Exception;

    /// <summary>מה קרה בטרנזקציה; Invalid = השיוך לא אפשרי (422).</summary>
    private enum Outcome { Saved, NotFound, Conflict, Invalid }

    /// <summary>
    /// מאפיין שעובר בירושה מאב לא משויך שוב (משנים אותו באב). מאפיין שמשויך כאן ממילא עובר בירושה לתתי-הקטגוריות, ולכן
    /// אותו מאפיין נמחק מהן (D37); ההגדרות של האב קובעות. מאפיין מוסתר אפשר להשאיר אם כבר משויך, אבל לא להוסיף.
    /// </summary>
    public async Task<AttributeResult<CategoryAttributesDto>> UpdateAsync(int categoryId,
        UpdateCategoryAttributesRequest request, CancellationToken ct)
    {
        await validator.EnsureValidAsync(request, ct);
        var expected = RowVersions.Decode(request.RowVersion)!;
        var requested = request.Bindings!;

        (Outcome Outcome, AttributeResult<CategoryAttributesDto>.Invalid? Invalid) result;
        try
        {
            result = await transactions.RunAsync<(Outcome, AttributeResult<CategoryAttributesDto>.Invalid?)>(async token =>
            {
                attributes.ClearTracking();
                var category = await attributes.FindCategoryWithBindingsAsync(categoryId, token);
                if (category is null)
                {
                    return (Outcome.NotFound, null);
                }

                if (!category.RowVersion.AsSpan().SequenceEqual(expected))
                {
                    return (Outcome.Conflict, null);
                }

                var all = await categories.ListAsync(token);
                var tree = new CategoryTree(all.Select(c => (c.Id, c.ParentId, c.Slug)));
                var names = all.ToDictionary(c => c.Id, c => c.Name);
                var ancestors = tree.SelfAndAncestors(categoryId).Skip(1).ToList();
                var inherited = (await attributes.GetBindingsAsync(ancestors, token))
                    .GroupBy(b => b.AttributeId).ToDictionary(g => g.Key, g => g.First().CategoryId);

                var attributeIds = requested.Select(b => b.AttributeId).ToList();
                // גם המאפיינים שמוסרים, בשביל השם בהודעת השגיאה.
                var library = (await attributes.GetManyAsync(
                        attributeIds.Concat(category.CategoryAttributes.Select(b => b.AttributeId)).Distinct().ToList(), token))
                    .ToDictionary(a => a.Id);
                var current = category.CategoryAttributes.ToDictionary(b => b.AttributeId);
                if (Check(requested, library, current, inherited, names) is { } invalid)
                {
                    return (Outcome.Invalid, invalid);
                }

                var descendants = tree.SubtreeOf(categoryId).Skip(1).ToList();
                var replaced = descendants.Count > 0
                    ? await attributes.GetBindingsForUpdateAsync(descendants, attributeIds, token)
                    : [];
                var removedOwn = category.CategoryAttributes.Where(b => !attributeIds.Contains(b.AttributeId)).ToList();

                // שימוש שמשתנה מווריאציה או מאפשרות מחיר (הסרה, מידע בלבד, או שיוך אחר שמחליף אותו בתת-קטגוריה) אסור
                // כשמוצרים בתת-העץ כבר משתמשים בו כך: הווריאציות שלהם היו נשארות בלי שיוך מתאים (D17).
                var newUsage = requested.ToDictionary(r => r.AttributeId, r => AttributeRules.ParseUsage(r.Usage)!.Value);
                var changes = removedOwn.Select(b => (Binding: b, Subtree: tree.SubtreeOf(categoryId).ToList(), NewUsage: (AttributeUsage?)null))
                    .Concat(category.CategoryAttributes.Where(b => newUsage.TryGetValue(b.AttributeId, out var u) && u != b.Usage)
                        .Select(b => (Binding: b, Subtree: tree.SubtreeOf(categoryId).ToList(), NewUsage: (AttributeUsage?)newUsage[b.AttributeId])))
                    .Concat(replaced.Where(b => b.Usage != newUsage[b.AttributeId])
                        .Select(b => (Binding: b, Subtree: tree.SubtreeOf(b.CategoryId).ToList(), NewUsage: (AttributeUsage?)newUsage[b.AttributeId])));
                foreach (var (binding, subtree, _) in changes.Where(c => c.Binding.Usage != AttributeUsage.Info))
                {
                    if (await attributes.HasPriceUsageAsync(binding.AttributeId, subtree, token))
                    {
                        var name = library.TryGetValue(binding.AttributeId, out var a) ? a.Name : binding.AttributeId.ToString();
                        return (Outcome.Invalid, new AttributeResult<CategoryAttributesDto>.Invalid("Bindings",
                            $"\"{name}\" יוצר וריאציות או תוספות מחיר במוצרים ב\"{names[binding.CategoryId]}\", ולכן אי אפשר להסיר אותו או לשנות את השימוש בו."));
                    }
                }

                var before = DescribeBindings(category.CategoryAttributes, library);
                foreach (var binding in replaced)
                {
                    attributes.RemoveBinding(binding);
                }

                foreach (var binding in removedOwn)
                {
                    attributes.RemoveBinding(binding);
                }

                // לתתי-קטגוריות שאיבדו שיוך מקדמים את ה-RowVersion, כדי שמסך פתוח שלהן יקבל 409 ולא ישמור מצב ישן.
                var touched = replaced.Select(b => b.CategoryId).Distinct().ToList();
                if (touched.Count > 0)
                {
                    foreach (var child in await attributes.GetCategoriesForUpdateAsync(touched, token))
                    {
                        child.UpdatedAt = DateTime.UtcNow;
                    }
                }

                for (var i = 0; i < requested.Count; i++)
                {
                    var r = requested[i];
                    if (!current.TryGetValue(r.AttributeId, out var binding))
                    {
                        binding = new CategoryAttribute { CategoryId = categoryId, AttributeId = r.AttributeId };
                        category.CategoryAttributes.Add(binding);
                    }

                    binding.IsRequired = r.IsRequired;
                    binding.IsFilter = r.IsFilter;
                    binding.Usage = AttributeRules.ParseUsage(r.Usage)!.Value;
                    binding.ShowInSpecs = r.ShowInSpecs;
                    binding.SortOrder = (i + 1) * 10;
                }

                // Removed bindings are only marked deleted and still sit in the collection until saved: leave them out.
                changeRecorder.Record(ChangeLogTypes.CategoryAttributes, categoryId, category.Name, ChangeLogActions.Updated,
                    FieldChanges.Between(before, DescribeBindings(
                        category.CategoryAttributes.Where(b => attributeIds.Contains(b.AttributeId)), library)));

                // השיוכים בטבלה אחרת; עדכון הזמן של הקטגוריה מקדם את ה-RowVersion שלה, כדי ששמירה מתחרה תזוהה.
                category.UpdatedAt = DateTime.UtcNow;
                if (!await attributes.TrySaveChangesAsync(token))
                {
                    throw new SaveFailedException();
                }

                return (Outcome.Saved, null);
            }, IsolationLevel.Serializable, ct);
        }
        catch (SaveFailedException)
        {
            attributes.ClearTracking();
            result = (Outcome.Conflict, null);
        }

        if (result.Invalid is { } rejected)
        {
            return rejected;
        }

        // המצב אחרי הטרנזקציה: החדש אחרי שמירה, או העדכני להצגה ב-409.
        var state = await attributeQuery.GetCategoryAttributesAsync(categoryId, ct);
        if (state is null || result.Outcome == Outcome.NotFound)
        {
            return new AttributeResult<CategoryAttributesDto>.NotFound();
        }

        if (result.Outcome == Outcome.Conflict)
        {
            return new AttributeResult<CategoryAttributesDto>.Conflict(state);
        }

        catalogCache.Invalidate();
        logger.LogInformation("Attributes of category {CategoryId} updated", categoryId);
        return new AttributeResult<CategoryAttributesDto>.Success(state);
    }

    /// <summary>כל מאפיין קיים, לא עובר בירושה, פעיל (או כבר משויך), ומתאים לסוג: מסנן לא לטקסט, מחיר רק לבחירה אחת.</summary>
    private static AttributeResult<CategoryAttributesDto>.Invalid? Check(IReadOnlyList<CategoryBindingRequest> requested,
        IReadOnlyDictionary<int, CatalogAttribute> library, IReadOnlyDictionary<int, CategoryAttribute> current,
        IReadOnlyDictionary<int, int> inherited, IReadOnlyDictionary<int, string> names)
    {
        foreach (var r in requested)
        {
            if (!library.TryGetValue(r.AttributeId, out var attribute))
            {
                return new("Bindings", $"המאפיין {r.AttributeId} לא נמצא.");
            }

            if (inherited.TryGetValue(r.AttributeId, out var from))
            {
                return new("Bindings", $"\"{attribute.Name}\" עובר בירושה מ\"{names[from]}\". משנים אותו שם.");
            }

            if (!attribute.IsActive && !current.ContainsKey(r.AttributeId))
            {
                return new("Bindings", $"\"{attribute.Name}\" מוסתר, ולכן אי אפשר להוסיף אותו לקטגוריה.");
            }

            if (r.IsFilter && !AttributeRules.CanFilter(attribute.DataType))
            {
                return new("Bindings", $"\"{attribute.Name}\" הוא טקסט חופשי, ולכן לא יכול להיות מסנן.");
            }

            if (AttributeRules.ParseUsage(r.Usage) != AttributeUsage.Info && !AttributeRules.CanAffectPrice(attribute.DataType))
            {
                return new("Bindings", $"\"{attribute.Name}\" לא יכול להשפיע על מחיר: זה אפשרי רק לבחירה של ערך אחד מרשימה.");
            }
        }

        return null;
    }

    /// <summary>
    /// השיוכים כפי שהיומן מציג אותם (D70): שורה לכל מאפיין, בשמו, עם ההגדרות שלו ומקומו בסדר. שיוך שהוסר נעלם מהרשימה.
    /// </summary>
    private static IReadOnlyList<(string Label, string? Value)> DescribeBindings(IEnumerable<CategoryAttribute> bindings,
        IReadOnlyDictionary<int, CatalogAttribute> library) =>
        bindings.OrderBy(b => b.SortOrder).Select((b, i) =>
        {
            // The name with the code: two attributes may share a name.
            var name = library.TryGetValue(b.AttributeId, out var a) ? $"{a.Name} ({a.Code})" : $"מאפיין {b.AttributeId}";
            var parts = new List<string>
            {
                b.Usage switch { AttributeUsage.Variant => "וריאציות", AttributeUsage.PriceOption => "אפשרות מחיר", _ => "מידע" },
            };
            if (b.IsRequired) parts.Add("חובה");
            if (b.IsFilter) parts.Add("מסנן באתר");
            if (b.ShowInSpecs) parts.Add("במפרט");
            parts.Add($"מקום {i + 1}");
            return (name, (string?)string.Join(", ", parts));
        }).ToList();
}
