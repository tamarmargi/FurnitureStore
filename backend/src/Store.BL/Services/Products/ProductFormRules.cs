using Store.BL.Dtos.Attributes;
using Store.BL.Dtos.Products;
using Store.BL.Validation;
using Store.DAL.Entities;

namespace Store.BL.Services.Products;

/// <summary>
/// בדיקת טופס המוצר מול המאפיינים של הקטגוריות שלו (D17, D37) ומול שדות החובה בפרסום (D39). מחזיר את השדה הראשון
/// שצריך לתקן, או null כשהכול תקין.
/// </summary>
public static class ProductFormRules
{
    /// <summary>שדה לתיקון והסבר.</summary>
    public sealed record Problem(string Field, string Message);

    /// <summary>
    /// existing = המוצר כפי שהוא עכשיו (או המקור בשכפול), כדי שמאפיין או ערך מוסתרים שכבר יש למוצר יישארו מותרים (D37).
    /// published = הסטטוס הוא Published או Hidden, ואז נבדקים גם שדות החובה.
    /// </summary>
    public static Problem? Check(SaveProductRequest r, bool published, SaleType saleType, ProductFormDto form, Product? existing)
    {
        var fields = form.Attributes.ToDictionary(a => a.AttributeId);
        var usedOptions = existing is null
            ? []
            : existing.Variants.SelectMany(v => v.AttributeValues.Select(a => a.OptionId))
                .Concat(existing.PriceOptions.Select(o => o.OptionId))
                .Concat(existing.AttributeValues.Where(a => a.OptionId is not null).Select(a => a.OptionId!.Value))
                .ToHashSet();
        var usedAttributes = existing is null
            ? []
            : existing.Variants.SelectMany(v => v.AttributeValues.Select(a => a.AttributeId))
                .Concat(existing.PriceOptions.Select(o => o.AttributeId))
                .Concat(existing.AttributeValues.Select(a => a.AttributeId))
                .ToHashSet();

        return CheckVariants(r.Variants ?? [], published, fields, usedAttributes, usedOptions)
               ?? CheckPriceOptions(r.PriceOptions ?? [], fields, usedAttributes, usedOptions)
               ?? CheckAttributes(r.Attributes ?? [], fields, usedAttributes, usedOptions)
               ?? CheckImages(r)
               ?? (published ? CheckPublish(r, saleType, form) : null);
    }

    /// <summary>
    /// ערכי הווריאציות שייכים למאפייני הווריאציה של הקטגוריה, ולא שתי וריאציות עם אותם ערכים. בפרסום: לכל וריאציה ערך
    /// בכל מאפיין וריאציה פעיל (או מוסתר שהמוצר כבר משתמש בו, D37); טיוטה נשמרת גם כשחסר ערך, למשל אחרי שנוסף לקטגוריה
    /// מאפיין וריאציה חדש. בלי מאפייני וריאציה יש וריאציה אחת לכל היותר.
    /// </summary>
    private static Problem? CheckVariants(IReadOnlyList<ProductVariantData> variants, bool published,
        Dictionary<int, ProductFormAttributeDto> fields, HashSet<int> usedAttributes, HashSet<int> usedOptions)
    {
        var variantFields = fields.Values
            .Where(f => f.Usage == nameof(AttributeUsage.Variant) && (f.IsActive || usedAttributes.Contains(f.AttributeId)))
            .ToList();
        if (variantFields.Count == 0 && variants.Count > 1)
        {
            return new(nameof(SaveProductRequest.Variants),
                "לקטגוריה של המוצר אין מאפייני וריאציה (כמו צבע או מידה), ולכן יש לו וריאציה אחת בלבד.");
        }

        var combinations = new HashSet<string>();
        for (var i = 0; i < variants.Count; i++)
        {
            var field = $"Variants[{i}].Options";
            var options = variants[i].Options ?? [];
            foreach (var option in options)
            {
                if (!fields.TryGetValue(option.AttributeId, out var attribute) || attribute.Usage != nameof(AttributeUsage.Variant))
                {
                    return new(field, "המאפיין אינו מאפיין וריאציה בקטגוריה של המוצר.");
                }

                if (CheckOption(attribute, option.OptionId, usedAttributes, usedOptions) is { } message)
                {
                    return new(field, message);
                }
            }

            if (published && variantFields.FirstOrDefault(f => options.All(o => o.AttributeId != f.AttributeId)) is { } missing)
            {
                return new(field, $"חסר {missing.Name} בווריאציה.");
            }

            var key = string.Join(',', options.OrderBy(o => o.AttributeId).Select(o => $"{o.AttributeId}:{o.OptionId}"));
            if (!combinations.Add(key))
            {
                return new(field, "יש כבר וריאציה עם אותם ערכים.");
            }
        }

        return null;
    }

    /// <summary>אפשרויות מחיר רק במאפיינים מסוג PriceOption של הקטגוריה, עם ערך של המאפיין.</summary>
    private static Problem? CheckPriceOptions(IReadOnlyList<ProductPriceOptionData> priceOptions,
        Dictionary<int, ProductFormAttributeDto> fields, HashSet<int> usedAttributes, HashSet<int> usedOptions)
    {
        for (var i = 0; i < priceOptions.Count; i++)
        {
            var field = $"PriceOptions[{i}]";
            if (!fields.TryGetValue(priceOptions[i].AttributeId, out var attribute) || attribute.Usage != nameof(AttributeUsage.PriceOption))
            {
                return new(field, "המאפיין אינו אפשרות מחיר בקטגוריה של המוצר.");
            }

            if (CheckOption(attribute, priceOptions[i].OptionId, usedAttributes, usedOptions) is { } message)
            {
                return new(field, message);
            }
        }

        return null;
    }

    /// <summary>ערכי מידע (Info) לפי סוג המאפיין: ערך אחד מהרשימה, כמה ערכים, מספר, כן/לא או טקסט.</summary>
    private static Problem? CheckAttributes(IReadOnlyList<ProductAttributeValueData> values,
        Dictionary<int, ProductFormAttributeDto> fields, HashSet<int> usedAttributes, HashSet<int> usedOptions)
    {
        for (var i = 0; i < values.Count; i++)
        {
            var value = values[i];
            var field = $"Attributes[{i}]";
            if (!fields.TryGetValue(value.AttributeId, out var attribute) || attribute.Usage != nameof(AttributeUsage.Info))
            {
                return new(field, "המאפיין לא שייך לקטגוריה של המוצר (או שהוא וריאציה או אפשרות מחיר).");
            }

            var optionIds = value.OptionIds ?? [];
            var shapeOk = attribute.DataType switch
            {
                nameof(AttributeDataType.Option) => optionIds.Count == 1,
                nameof(AttributeDataType.MultiOption) => optionIds.Count >= 1,
                nameof(AttributeDataType.Number) => value.Number is not null && optionIds.Count == 0,
                nameof(AttributeDataType.Boolean) => value.Bool is not null && optionIds.Count == 0,
                _ => !string.IsNullOrWhiteSpace(value.Text) && optionIds.Count == 0,
            };
            if (!shapeOk)
            {
                return new(field, attribute.DataType switch
                {
                    nameof(AttributeDataType.Option) => $"ב{attribute.Name} בוחרים ערך אחד.",
                    nameof(AttributeDataType.MultiOption) => $"ב{attribute.Name} בוחרים ערך אחד לפחות.",
                    nameof(AttributeDataType.Number) => $"{attribute.Name}: חסר מספר.",
                    nameof(AttributeDataType.Boolean) => $"{attribute.Name}: חסר כן או לא.",
                    _ => $"{attribute.Name}: חסר טקסט.",
                });
            }

            foreach (var optionId in optionIds)
            {
                if (CheckOption(attribute, optionId, usedAttributes, usedOptions) is { } message)
                {
                    return new(field, message);
                }
            }
        }

        return null;
    }

    /// <summary>תמונה של צבע: הערך חייב להופיע בווריאציות או באפשרויות המחיר של המוצר.</summary>
    private static Problem? CheckImages(SaveProductRequest r)
    {
        var images = r.Images ?? [];
        var productOptions = (r.Variants ?? []).SelectMany(v => v.Options ?? []).Select(o => o.OptionId)
            .Concat((r.PriceOptions ?? []).Select(o => o.OptionId))
            .ToHashSet();
        for (var i = 0; i < images.Count; i++)
        {
            if (images[i].OptionId is { } optionId && !productOptions.Contains(optionId))
            {
                return new($"Images[{i}].OptionId", "התמונה משויכת לערך (צבע) שאין במוצר.");
            }
        }

        return null;
    }

    /// <summary>
    /// שדות החובה לפרסום: מק"ט, וריאציה אחת לפחות עם מק"ט (ומחיר, ברכישה באתר), תמונה, ומאפייני החובה של הקטגוריה.
    /// </summary>
    private static Problem? CheckPublish(SaveProductRequest r, SaleType saleType, ProductFormDto form)
    {
        const string Suffix = " (חובה לפני פרסום; אפשר לשמור כטיוטה).";
        if (string.IsNullOrWhiteSpace(r.Sku))
        {
            return new(nameof(SaveProductRequest.Sku), "חסר מק\"ט" + Suffix);
        }

        var variants = r.Variants ?? [];
        if (variants.Count == 0)
        {
            return new(nameof(SaveProductRequest.Variants), "חסרה וריאציה עם מחיר ומלאי" + Suffix);
        }

        for (var i = 0; i < variants.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(variants[i].Sku))
            {
                return new($"Variants[{i}].Sku", "חסר מק\"ט לווריאציה" + Suffix);
            }

            if (saleType == SaleType.Purchase && variants[i].Price is null or 0)
            {
                return new($"Variants[{i}].Price", "חסר מחיר לווריאציה" + Suffix);
            }
        }

        if ((r.Images ?? []).Count == 0)
        {
            return new(nameof(SaveProductRequest.Images), "חסרה תמונה ראשית" + Suffix);
        }

        var values = (r.Attributes ?? []).Select(a => a.AttributeId).ToHashSet();
        if (form.Attributes.FirstOrDefault(a => a is { IsRequired: true, IsActive: true }
                                                && a.Usage == nameof(AttributeUsage.Info) && !values.Contains(a.AttributeId)) is { } missing)
        {
            return new(nameof(SaveProductRequest.Attributes), $"חסר {missing.Name}" + Suffix);
        }

        return null;
    }

    /// <summary>
    /// הערך שייך למאפיין; מאפיין או ערך מוסתרים מותרים רק כשהמוצר כבר משתמש בהם (D37). מחזיר הסבר, או null.
    /// </summary>
    private static string? CheckOption(ProductFormAttributeDto attribute, int optionId, HashSet<int> usedAttributes,
        HashSet<int> usedOptions)
    {
        if (!attribute.IsActive && !usedAttributes.Contains(attribute.AttributeId))
        {
            return $"המאפיין {attribute.Name} מוסתר, ואי אפשר להוסיף אותו למוצר.";
        }

        var option = attribute.Options.FirstOrDefault(o => o.Id == optionId);
        if (option is null)
        {
            return $"הערך לא שייך למאפיין {attribute.Name}.";
        }

        return option.IsActive || usedOptions.Contains(optionId)
            ? null
            : $"הערך {option.Label} מוסתר, ואי אפשר להוסיף אותו למוצר.";
    }

    /// <summary>הסטטוס שדורש את שדות החובה: כל מה שאינו טיוטה.</summary>
    public static bool RequiresPublishFields(ProductStatus status) => status != ProductStatus.Draft;
}
