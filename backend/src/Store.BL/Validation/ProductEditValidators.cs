using System.Text.RegularExpressions;
using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Products;
using Store.DAL.Entities;

namespace Store.BL.Validation;

/// <summary>
/// בדיקת הצורה של טופס המוצר (T-42): אורכים, טווחים, ערכים מוכרים וכפילויות. ההתאמה למאפייני הקטגוריה, למק"טים
/// התפוסים ולשדות החובה בפרסום נבדקת בשירות (422).
/// </summary>
public sealed partial class SaveProductRequestValidator : AbstractValidator<SaveProductRequest>
{
    public const int MaxVariants = 200;
    public const int MaxImages = 30;
    public const int MaxCategories = 20;
    public const int MaxPriceOptions = 100;
    public const int MaxAddons = 20;
    public const int MaxAttributes = 100;
    public const int MaxRelated = 20;
    public const decimal MaxPrice = 1_000_000m;

    /// <summary>הכללים לכל שדה, ולכל פריט ברשימות.</summary>
    public SaveProductRequestValidator()
    {
        RuleFor(r => r.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("חסר שם המוצר.")
            .MaximumLength(200).WithMessage("השם ארוך מדי (עד 200 תווים).");
        RuleFor(r => r.Sku).ValidSku();
        RuleFor(r => r.Slug)
            .MaximumLength(ProductPaths.MaxSlugLength).WithMessage($"הכתובת ארוכה מדי (עד {ProductPaths.MaxSlugLength} תווים).")
            .Must(s => SlugPattern().IsMatch(s!.Trim().ToLowerInvariant()))
            .WithMessage("הכתובת יכולה להכיל רק אותיות באנגלית, ספרות ומקפים (למשל sofa-rome).")
            .When(r => !string.IsNullOrWhiteSpace(r.Slug));
        RuleFor(r => r.ShortLine).MaximumLength(500).WithMessage("שורת התיאור ארוכה מדי (עד 500 תווים).");
        RuleFor(r => r.Description).MaximumLength(20_000).WithMessage("התיאור ארוך מדי.");
        RuleFor(r => r.CareInstructions).MaximumLength(20_000).WithMessage("הוראות הטיפול ארוכות מדי.");
        RuleFor(r => r.BrandId).GreaterThan(0).When(r => r.BrandId is not null).WithMessage("מותג לא תקין.");

        RuleFor(r => r.CategoryIds)
            .Must(c => c is { Count: > 0 }).WithMessage("יש לבחור קטגוריה אחת לפחות.")
            .Must(c => c is null || c.Count <= MaxCategories).WithMessage($"אפשר עד {MaxCategories} קטגוריות.")
            .Must(c => c is null || c.All(id => id > 0)).WithMessage("קטגוריה לא תקינה.")
            .Must(c => c is null || c.Distinct().Count() == c.Count).WithMessage("קטגוריה מופיעה פעמיים.");
        RuleFor(r => r.PrimaryCategoryId)
            .Must((r, id) => id is null || r.CategoryIds?.Contains(id.Value) == true)
            .WithMessage("הקטגוריה הראשית חייבת להיות אחת מהקטגוריות של המוצר.");

        RuleFor(r => r.SaleType)
            .Must(s => ProductEditRules.ParseSaleType(s) is not null).WithMessage("סוג מכירה לא מוכר. אפשר: Purchase, Quote.");
        RuleFor(r => r.Status)
            .Must(s => AdminProductQueryParametersValidator.ParseStatus(s) is not null)
            .WithMessage("סטטוס לא מוכר. אפשר: Draft, Published, Hidden.");
        RuleFor(r => r.Labels)
            .Must(l => l is null || l.All(x => ProductEditRules.ParseLabel(x) is not null))
            .WithMessage("תווית לא מוכרת. אפשר: New, BestSeller, CustomMade, WeeklyDeal.");

        RuleFor(r => r.WarrantyYears).InclusiveBetween(0, 50).When(r => r.WarrantyYears is not null)
            .WithMessage("האחריות חייבת להיות בין 0 ל-50 שנים.");
        RuleFor(r => r.LeadTimeMinDays).LeadTime();
        RuleFor(r => r.LeadTimeMaxDays).LeadTime()
            .GreaterThanOrEqualTo(r => r.LeadTimeMinDays).When(r => r.LeadTimeMinDays is not null && r.LeadTimeMaxDays is not null)
            .WithMessage("זמן האספקה המרבי קצר מהמזערי.");
        RuleFor(r => r.Width).Dimension("הרוחב");
        RuleFor(r => r.Depth).Dimension("העומק");
        RuleFor(r => r.Height).Dimension("הגובה");
        RuleFor(r => r.DeliveryFee)
            .NotNull().WithMessage("חסר מחיר ההובלה (0 = הובלה חינם).")
            .InclusiveBetween(0m, 100_000m).WithMessage("מחיר ההובלה חייב להיות בין 0 ל-100,000.")
            .PrecisionScale(12, 2, true).WithMessage("מחיר ההובלה יכול לכלול עד שתי ספרות אחרי הנקודה.");
        RuleFor(r => r.VideoUrl).SafeUrl("קישור הסרטון").When(r => !string.IsNullOrEmpty(r.VideoUrl));
        RuleFor(r => r.SeoTitle).MaximumLength(200).WithMessage("כותרת ה-SEO ארוכה מדי (עד 200 תווים).");
        RuleFor(r => r.SeoDescription).MaximumLength(500).WithMessage("תיאור ה-SEO ארוך מדי (עד 500 תווים).");
        RuleFor(r => r.RowVersion).OptionalRowVersion();

        RuleFor(r => r.Variants)
            .Must(v => v is null || v.Count <= MaxVariants).WithMessage($"אפשר עד {MaxVariants} וריאציות.")
            .Must(v => v is null || v.All(x => x is not null)).WithMessage("וריאציה ריקה ברשימה.")
            .Must(v => v is null || Distinct(v.Where(x => x?.Id is not null).Select(x => x!.Id)))
            .WithMessage("וריאציה מופיעה פעמיים.")
            .Must(v => v is null || Distinct(v.Where(x => !string.IsNullOrWhiteSpace(x?.Sku)).Select(x => ProductEditRules.NormalizeSku(x!.Sku))))
            .WithMessage("אותו מק\"ט מופיע בשתי וריאציות.");
        RuleForEach(r => r.Variants).ChildRules(v =>
        {
            v.RuleFor(x => x.Id).GreaterThan(0).When(x => x.Id is not null).WithMessage("וריאציה לא תקינה.");
            v.RuleFor(x => x.Sku).ValidSku();
            v.RuleFor(x => x.Price).Price("המחיר");
            v.RuleFor(x => x.SalePrice).Price("מחיר המבצע")
                .LessThan(x => x.Price!.Value).When(x => x.SalePrice is not null && x.Price is not null)
                .WithMessage("מחיר המבצע חייב להיות נמוך מהמחיר.");
            v.RuleFor(x => x.Stock).InclusiveBetween(0, 1_000_000).When(x => x.Stock is not null)
                .WithMessage("המלאי חייב להיות בין 0 ל-1,000,000 (ריק = ייצור לפי הזמנה).");
            v.RuleFor(x => x.LeadTimeMinDays).LeadTime();
            v.RuleFor(x => x.LeadTimeMaxDays).LeadTime()
                .GreaterThanOrEqualTo(x => x.LeadTimeMinDays).When(x => x.LeadTimeMinDays is not null && x.LeadTimeMaxDays is not null)
                .WithMessage("זמן האספקה המרבי קצר מהמזערי.");
            v.RuleFor(x => x.Options)
                .Must(o => o is null || o.All(x => x is not null)).WithMessage("ערך ריק בווריאציה.")
                .Must(o => o is null || Distinct(o.Where(x => x is not null).Select(x => (int?)x.AttributeId)))
                .WithMessage("אותו מאפיין מופיע פעמיים בווריאציה.");
            v.RuleFor(x => x.RowVersion)
                .Must(rv => RowVersions.Decode(rv) is not null).When(x => x.Id is not null)
                .WithMessage("חסר RowVersion של הווריאציה. יש לטעון את המוצר מחדש.");
        }).When(r => r.Variants is not null && r.Variants.All(x => x is not null));

        RuleFor(r => r.PriceOptions)
            .Must(o => o is null || o.Count <= MaxPriceOptions).WithMessage($"אפשר עד {MaxPriceOptions} אפשרויות מחיר.")
            .Must(o => o is null || o.All(x => x is not null)).WithMessage("אפשרות מחיר ריקה ברשימה.")
            .Must(o => o is null || o.Where(x => x is not null).Select(x => (x.AttributeId, x.OptionId)).Distinct().Count() ==
                o.Count(x => x is not null))
            .WithMessage("אותה אפשרות מחיר מופיעה פעמיים.");
        RuleForEach(r => r.PriceOptions).ChildRules(o =>
            o.RuleFor(x => x.PriceDelta).Delta("התוספת למחיר"))
            .When(r => r.PriceOptions is not null && r.PriceOptions.All(x => x is not null));

        RuleFor(r => r.Addons)
            .Must(a => a is null || a.Count <= MaxAddons).WithMessage($"אפשר עד {MaxAddons} תוספות.")
            .Must(a => a is null || a.All(x => x is not null)).WithMessage("תוספת ריקה ברשימה.")
            .Must(a => a is null || Distinct(a.Where(x => x?.Id is not null).Select(x => x!.Id)))
            .WithMessage("תוספת מופיעה פעמיים.");
        RuleForEach(r => r.Addons).ChildRules(a =>
        {
            a.RuleFor(x => x.Id).GreaterThan(0).When(x => x.Id is not null).WithMessage("תוספת לא תקינה.");
            a.RuleFor(x => x.Name)
                .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("חסר שם התוספת.")
                .MaximumLength(200).WithMessage("שם התוספת ארוך מדי (עד 200 תווים).");
            a.RuleFor(x => x.PriceDelta).Delta("מחיר התוספת");
        }).When(r => r.Addons is not null && r.Addons.All(x => x is not null));

        RuleFor(r => r.Attributes)
            .Must(a => a is null || a.Count <= MaxAttributes).WithMessage($"אפשר עד {MaxAttributes} מאפיינים.")
            .Must(a => a is null || a.All(x => x is not null)).WithMessage("מאפיין ריק ברשימה.")
            .Must(a => a is null || Distinct(a.Where(x => x is not null).Select(x => (int?)x.AttributeId)))
            .WithMessage("אותו מאפיין מופיע פעמיים.");
        RuleForEach(r => r.Attributes).ChildRules(a =>
        {
            a.RuleFor(x => x.OptionIds)
                .Must(o => o is null || Distinct(o.Select(id => (int?)id))).WithMessage("אותו ערך מופיע פעמיים.")
                .Must(o => o is null || o.Count <= 50).WithMessage("אפשר עד 50 ערכים.");
            a.RuleFor(x => x.Number).InclusiveBetween(-1_000_000_000m, 1_000_000_000m).When(x => x.Number is not null)
                .WithMessage("המספר מחוץ לטווח.")
                .PrecisionScale(12, 3, true).WithMessage("המספר יכול לכלול עד שלוש ספרות אחרי הנקודה.");
            a.RuleFor(x => x.Text).MaximumLength(500).WithMessage("הטקסט ארוך מדי (עד 500 תווים).");
        }).When(r => r.Attributes is not null && r.Attributes.All(x => x is not null));

        RuleFor(r => r.Images)
            .Must(i => i is null || i.Count <= MaxImages).WithMessage($"אפשר עד {MaxImages} תמונות.")
            .Must(i => i is null || i.All(x => x is not null)).WithMessage("תמונה ריקה ברשימה.")
            .Must(i => i is null || i.Count(x => x?.IsMain == true) <= 1).WithMessage("רק תמונה אחת יכולה להיות ראשית.");
        RuleForEach(r => r.Images).ChildRules(i =>
        {
            i.RuleFor(x => x.Url)
                .Must(u => !string.IsNullOrWhiteSpace(u)).WithMessage("חסר קישור לתמונה.")
                .SafeUrl("קישור התמונה").When(x => !string.IsNullOrWhiteSpace(x.Url));
            i.RuleFor(x => x.Alt).MaximumLength(200).WithMessage("הטקסט החלופי ארוך מדי (עד 200 תווים).");
            i.RuleFor(x => x.OptionId).GreaterThan(0).When(x => x.OptionId is not null).WithMessage("ערך לא תקין.");
        }).When(r => r.Images is not null && r.Images.All(x => x is not null));

        RuleFor(r => r.Related)
            .Must(l => l is null || l.Count <= MaxRelated).WithMessage($"אפשר עד {MaxRelated} מוצרים קשורים.")
            .Must(l => l is null || l.All(x => x is not null)).WithMessage("מוצר קשור ריק ברשימה.")
            .Must(l => l is null || l.Where(x => x is not null).Select(x => (x.ProductId, x.Type?.ToLowerInvariant())).Distinct()
                .Count() == l.Count(x => x is not null))
            .WithMessage("אותו מוצר קשור מופיע פעמיים.");
        RuleForEach(r => r.Related).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductId).GreaterThan(0).WithMessage("מוצר לא תקין.");
            l.RuleFor(x => x.Type).Must(t => ProductEditRules.ParseRelatedType(t) is not null)
                .WithMessage("סוג קישור לא מוכר. אפשר: Similar, Complete.");
        }).When(r => r.Related is not null && r.Related.All(x => x is not null));
    }

    /// <summary>אין ערך שמופיע פעמיים.</summary>
    private static bool Distinct<T>(IEnumerable<T> values)
    {
        var list = values.ToList();
        return list.Distinct().Count() == list.Count;
    }

    /// <summary>מילים באנגלית קטנה או ספרות, מופרדות במקף אחד (כמו בקטגוריות).</summary>
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}

/// <summary>בדיקת בקשה ל"צור את כל השילובים": עד 5 מאפיינים, ועד 200 שילובים.</summary>
public sealed class VariantCombinationsRequestValidator : AbstractValidator<VariantCombinationsRequest>
{
    public const int MaxCombinations = SaveProductRequestValidator.MaxVariants;

    /// <summary>מאפיינים שונים, ערכים שונים בכל אחד, ומכפלת מספר הערכים עד 200.</summary>
    public VariantCombinationsRequestValidator()
    {
        RuleFor(r => r.Sku).ValidSku();
        RuleFor(r => r.Attributes)
            .Cascade(CascadeMode.Stop)
            .Must(a => a is { Count: > 0 }).WithMessage("לא נבחרו מאפיינים.")
            .Must(a => a!.Count <= 5).WithMessage("אפשר עד 5 מאפייני וריאציה.")
            .Must(a => a!.All(x => x is not null && x.AttributeId > 0)).WithMessage("מאפיין לא תקין.")
            .Must(a => a!.Select(x => x.AttributeId).Distinct().Count() == a!.Count).WithMessage("אותו מאפיין מופיע פעמיים.")
            .Must(a => a!.All(x => x.OptionIds is { Count: > 0 })).WithMessage("לכל מאפיין יש לבחור ערך אחד לפחות.")
            .Must(a => a!.All(x => x.OptionIds!.Distinct().Count() == x.OptionIds!.Count)).WithMessage("אותו ערך נבחר פעמיים.")
            .Must(a => a!.Aggregate(1L, (n, x) => Math.Min(n * x.OptionIds!.Count, MaxCombinations + 1)) <= MaxCombinations)
            .WithMessage($"אפשר עד {MaxCombinations} שילובים.");
    }
}

/// <summary>בדיקת בקשת שחזור: RowVersion חובה.</summary>
public sealed class RestoreProductRequestValidator : AbstractValidator<RestoreProductRequest>
{
    /// <summary>RowVersion תקין.</summary>
    public RestoreProductRequestValidator() =>
        RuleFor(r => r.RowVersion)
            .Must(v => RowVersions.Decode(v) is not null).WithMessage("חסר RowVersion תקין. יש לטעון את המוצר מחדש.");
}

/// <summary>פענוח הערכים הטקסטואליים של טופס המוצר, ונרמול מק"ט.</summary>
public static class ProductEditRules
{
    /// <summary>סוג המכירה לפי שמו, או null.</summary>
    public static SaleType? ParseSaleType(string? value) => ParseEnum<SaleType>(value);

    /// <summary>תווית לפי שמה (רק תווית אחת, לא None), או null.</summary>
    public static ProductLabels? ParseLabel(string? value) =>
        ParseEnum<ProductLabels>(value) is { } label && label != ProductLabels.None && !value!.Contains(',') ? label : null;

    /// <summary>סוג הקישור לפי שמו, או null.</summary>
    public static RelatedProductType? ParseRelatedType(string? value) => ParseEnum<RelatedProductType>(value);

    /// <summary>מק"ט להשוואה ולאינדקס הייחודי: בלי רווחים מסביב, באותיות גדולות. ריק כשלא נשלח.</summary>
    public static string NormalizeSku(string? sku) => (sku ?? "").Trim().ToUpperInvariant();

    /// <summary>ערך של Enum לפי שמו בלי תלות באותיות גדולות, לא מספר, ומוגדר.</summary>
    private static T? ParseEnum<T>(string? value) where T : struct, Enum =>
        Enum.TryParse<T>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !int.TryParse(value, out _)
            ? parsed
            : null;
}

/// <summary>כללים משותפים לטופס המוצר.</summary>
internal static class ProductEditRuleExtensions
{
    /// <summary>מק"ט רשות (חובה רק בפרסום): עד 64 תווים, בלי רווחים בתוכו.</summary>
    public static IRuleBuilderOptions<T, string?> ValidSku<T>(this IRuleBuilder<T, string?> rule) => rule
        .Must(s => s is null || s.Trim().Length <= 64).WithMessage("המק\"ט ארוך מדי (עד 64 תווים).")
        .Must(s => s is null || !s.Trim().Any(char.IsWhiteSpace)).WithMessage("המק\"ט לא יכול להכיל רווחים.");

    /// <summary>מחיר רשות (חובה רק בפרסום): 0 עד מיליון, עד שתי ספרות אחרי הנקודה.</summary>
    public static IRuleBuilderOptions<T, decimal?> Price<T>(this IRuleBuilder<T, decimal?> rule, string label) => rule
        .InclusiveBetween(0m, SaveProductRequestValidator.MaxPrice).WithMessage($"{label} חייב להיות בין 0 ל-1,000,000.")
        .PrecisionScale(12, 2, true).WithMessage($"{label} יכול לכלול עד שתי ספרות אחרי הנקודה.");

    /// <summary>תוספת למחיר, גם שלילית ("בלי ידיות").</summary>
    public static IRuleBuilderOptions<T, decimal> Delta<T>(this IRuleBuilder<T, decimal> rule, string label) => rule
        .InclusiveBetween(-SaveProductRequestValidator.MaxPrice, SaveProductRequestValidator.MaxPrice)
        .WithMessage($"{label} חייב להיות בין ‎-1,000,000 ל-1,000,000.")
        .PrecisionScale(12, 2, true).WithMessage($"{label} יכול לכלול עד שתי ספרות אחרי הנקודה.");

    /// <summary>זמן אספקה רשות, 0 עד 365 ימים.</summary>
    public static IRuleBuilderOptions<T, int?> LeadTime<T>(this IRuleBuilder<T, int?> rule) => rule
        .InclusiveBetween(0, 365).WithMessage("זמן האספקה חייב להיות בין 0 ל-365 ימים.");

    /// <summary>מידה רשות בס"מ, 1 עד 10,000.</summary>
    public static IRuleBuilderOptions<T, int?> Dimension<T>(this IRuleBuilder<T, int?> rule, string label) => rule
        .InclusiveBetween(1, 10_000).WithMessage($"{label} חייב להיות בין 1 ל-10,000 ס\"מ.");
}
