using System.Text.RegularExpressions;
using FluentValidation;
using Store.BL.Dtos.Attributes;
using Store.DAL.Entities;

namespace Store.BL.Validation;

/// <summary>
/// בדיקת מאפיין: שם, סוג מוכר, קוד באנגלית (רשות), יחידה רק למספר, וערכים רק לבחירה מרשימה: לפחות אחד, עד 200, בלי
/// שמות כפולים, ועיגול צבע או תמונה (לא שניהם). חוקי השינוי מול מוצרים קיימים נבדקים בשירות (422).
/// </summary>
public sealed partial class SaveAttributeRequestValidator : AbstractValidator<SaveAttributeRequest>
{
    public const int MaxOptions = 200;

    /// <summary>הכללים לכל שדה.</summary>
    public SaveAttributeRequestValidator()
    {
        RuleFor(r => r.RowVersion).OptionalRowVersion();
        RuleFor(r => r.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("חסר שם.")
            .MaximumLength(200).WithMessage("השם ארוך מדי (עד 200 תווים).");
        RuleFor(r => r.Code)
            .Must(c => CodePattern().IsMatch(c!.Trim()))
            .When(r => !string.IsNullOrWhiteSpace(r.Code))
            .WithMessage("הקוד יכול להכיל רק אותיות באנגלית קטנות, ספרות וקו תחתון, ולהתחיל באות (למשל seat_count).")
            .Must(c => !AutoCodePattern().IsMatch(c!.Trim()))
            .When(r => !string.IsNullOrWhiteSpace(r.Code))
            .WithMessage("קודים בצורה a ואחריו מספר (למשל a12) שמורים לקודים אוטומטיים.");
        RuleFor(r => r.DataType)
            .Must(t => AttributeRules.ParseType(t) is not null)
            .WithMessage("סוג לא מוכר. אפשר: Option, MultiOption, Number, Boolean, Text.");
        RuleFor(r => r.Unit)
            .MaximumLength(20).WithMessage("היחידה ארוכה מדי (עד 20 תווים).")
            .Must((r, u) => string.IsNullOrWhiteSpace(u) || AttributeRules.ParseType(r.DataType) == AttributeDataType.Number)
            .WithMessage("יחידה מתאימה רק למאפיין מספרי.");

        When(r => AttributeRules.ParseType(r.DataType) is AttributeDataType.Option or AttributeDataType.MultiOption, () =>
        {
            RuleFor(r => r.Options)
                .NotEmpty().WithMessage("למאפיין מסוג בחירה מרשימה צריך לפחות ערך אחד.")
                .Must(o => o is null || o.Count <= MaxOptions).WithMessage($"אפשר עד {MaxOptions} ערכים.")
                .Must(o => o is null || o.Where(x => x?.Label is not null)
                    .Select(x => x.Label!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == o.Count)
                .WithMessage("יש ערך שמופיע פעמיים.")
                .Must(o => o is null || o.Where(x => x?.Id is not null).Select(x => x.Id).Distinct().Count()
                    == o.Count(x => x?.Id is not null))
                .WithMessage("יש ערך שמופיע פעמיים.");
            RuleForEach(r => r.Options)
                .NotNull().WithMessage("ערך ריק.")
                .ChildRules(o =>
                {
                    o.RuleFor(x => x.Label)
                        .Must(l => !string.IsNullOrWhiteSpace(l)).WithMessage("חסר שם לערך.")
                        .MaximumLength(200).WithMessage("שם הערך ארוך מדי (עד 200 תווים).");
                    o.RuleFor(x => x.HexColor)
                        .Must(h => HexPattern().IsMatch(h!))
                        .When(x => !string.IsNullOrEmpty(x.HexColor))
                        .WithMessage("צבע צריך להיות בפורמט #RRGGBB.");
                    o.RuleFor(x => x.SwatchUrl).SafeUrl("קישור התמונה").When(x => !string.IsNullOrEmpty(x.SwatchUrl));
                    o.RuleFor(x => x)
                        .Must(x => string.IsNullOrEmpty(x.HexColor) || string.IsNullOrEmpty(x.SwatchUrl))
                        .WithName("HexColor")
                        .WithMessage("לערך יש עיגול צבע או תמונה, לא שניהם.");
                });
        }).Otherwise(() =>
            RuleFor(r => r.Options)
                .Must(o => o is null || o.Count == 0)
                .WithMessage("ערכים לבחירה מתאימים רק למאפיין מסוג בחירה מרשימה."));
    }

    /// <summary>מתחיל באות אנגלית קטנה, עד 50 תווים.</summary>
    [GeneratedRegex("^[a-z][a-z0-9_]{1,49}$")]
    private static partial Regex CodePattern();

    /// <summary>הצורה של קוד אוטומטי (a12), שמורה לשרת.</summary>
    [GeneratedRegex("^a[0-9]+$")]
    private static partial Regex AutoCodePattern();

    /// <summary>#RRGGBB.</summary>
    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexPattern();
}

/// <summary>בדיקת המאפיינים של קטגוריה: עד 100, בלי כפולים, שימוש מוכר.</summary>
public sealed class UpdateCategoryAttributesRequestValidator : AbstractValidator<UpdateCategoryAttributesRequest>
{
    public const int MaxBindings = 100;

    /// <summary>RowVersion של הקטגוריה חובה; סוג המאפיין מול השימוש נבדק בשירות (422).</summary>
    public UpdateCategoryAttributesRequestValidator()
    {
        RuleFor(r => r.RowVersion)
            .Must(v => Domain.RowVersions.Decode(v) is not null)
            .WithMessage("חסר RowVersion תקין. יש לטעון את הקטגוריה מחדש.");
        RuleFor(r => r.Bindings)
            .NotNull().WithMessage("חסרה רשימת המאפיינים.")
            .Must(b => b is null || b.Count <= MaxBindings).WithMessage($"אפשר עד {MaxBindings} מאפיינים.")
            .Must(b => b is null || b.Where(x => x is not null).Select(x => x.AttributeId).Distinct().Count() == b.Count)
            .WithMessage("מאפיין מופיע פעמיים.");
        RuleForEach(r => r.Bindings)
            .NotNull().WithMessage("מאפיין ריק.")
            .ChildRules(b => b.RuleFor(x => x.Usage)
                .Must(u => AttributeRules.ParseUsage(u) is not null)
                .WithMessage("שימוש לא מוכר. אפשר: Info, Variant, PriceOption."));
    }
}

/// <summary>המרת סוג ושימוש מטקסט, וכללים משותפים לסוגים.</summary>
public static class AttributeRules
{
    /// <summary>הסוג לפי שמו (בלי תלות באותיות גדולות), או null.</summary>
    public static AttributeDataType? ParseType(string? value) =>
        Enum.TryParse<AttributeDataType>(value, ignoreCase: true, out var type) && Enum.IsDefined(type) &&
        !int.TryParse(value, out _) ? type : null;

    /// <summary>השימוש לפי שמו, או null.</summary>
    public static AttributeUsage? ParseUsage(string? value) =>
        Enum.TryParse<AttributeUsage>(value, ignoreCase: true, out var usage) && Enum.IsDefined(usage) &&
        !int.TryParse(value, out _) ? usage : null;

    /// <summary>בחירה מרשימה (ערך אחד או כמה): יש לו ערכים.</summary>
    public static bool HasOptions(AttributeDataType type) => type is AttributeDataType.Option or AttributeDataType.MultiOption;

    /// <summary>מסננים לפי כל סוג חוץ מטקסט חופשי.</summary>
    public static bool CanFilter(AttributeDataType type) => type != AttributeDataType.Text;

    /// <summary>וריאציה ואפשרות מחיר צריכות ערך אחד מרשימה (D17).</summary>
    public static bool CanAffectPrice(AttributeDataType type) => type == AttributeDataType.Option;
}
