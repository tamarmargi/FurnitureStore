using System.Text.RegularExpressions;
using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Coupons;
using Store.DAL.Entities;

namespace Store.BL.Validation;

/// <summary>בדיקת פרמטרי רשימת הקופונים.</summary>
public sealed class AdminCouponQueryParametersValidator : PagedQueryValidator<AdminCouponQueryParameters>
{
    public static readonly string[] States = ["active", "inactive"];

    /// <summary>עד 100 בעמוד; מצב מהרשימה; חיפוש עד 50 תווים.</summary>
    public AdminCouponQueryParametersValidator() : base(AdminCouponQueryParameters.MaxPageSize)
    {
        RuleFor(q => q.State)
            .Must(s => s is null || States.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage("מצב לא מוכר. אפשר: active, inactive.");
        RuleFor(q => q.Q).MaximumLength(50).WithMessage("טקסט החיפוש ארוך מדי.");
    }
}

/// <summary>בדיקת טופס הקופון (F32, D41): קוד, סוג וערך, מינימום, תאריכים ומכסה.</summary>
public sealed partial class SaveCouponRequestValidator : AbstractValidator<SaveCouponRequest>
{
    private static readonly DateOnly MinDate = new(2020, 1, 1);
    private static readonly DateOnly MaxDate = new(2100, 12, 31);

    /// <summary>הכללים לכל שדה.</summary>
    public SaveCouponRequestValidator()
    {
        RuleFor(r => r.Code)
            .Cascade(CascadeMode.Stop)
            .Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage("חסר קוד הקופון.")
            .Must(c => CodePattern().IsMatch(CouponRules.NormalizeCode(c)))
            .WithMessage("הקוד יכול להכיל 4 עד 30 אותיות באנגלית, ספרות ומקפים (למשל SUMMER-10).");
        RuleFor(r => r.Type)
            .Must(t => ParseType(t) is not null).WithMessage("סוג לא מוכר. אפשר: Percent, FixedAmount.");
        RuleFor(r => r.Value)
            .NotNull().WithMessage("חסר ערך ההנחה.")
            .PrecisionScale(12, 2, true).WithMessage("הערך יכול לכלול עד שתי ספרות אחרי הנקודה.");
        RuleFor(r => r.Value)
            .InclusiveBetween(1m, 90m).When(r => ParseType(r.Type) == CouponType.Percent)
            .WithMessage("הנחה באחוזים חייבת להיות בין 1 ל-90.");
        RuleFor(r => r.Value)
            .InclusiveBetween(1m, 100_000m).When(r => ParseType(r.Type) == CouponType.FixedAmount)
            .WithMessage("הנחה בסכום חייבת להיות בין 1 ל-100,000 ש\"ח.");
        RuleFor(r => r.MinOrderAmount)
            .InclusiveBetween(1m, 1_000_000m).WithMessage("סכום המינימום חייב להיות בין 1 ל-1,000,000 ש\"ח.")
            .PrecisionScale(12, 2, true).WithMessage("סכום המינימום יכול לכלול עד שתי ספרות אחרי הנקודה.");
        RuleFor(r => r.CategoryId).GreaterThan(0).When(r => r.CategoryId is not null).WithMessage("קטגוריה לא תקינה.");
        RuleFor(r => r.ValidFrom).InclusiveBetween(MinDate, MaxDate).When(r => r.ValidFrom is not null)
            .WithMessage("תאריך ההתחלה חייב להיות בין 2020 ל-2100.");
        RuleFor(r => r.ValidTo).InclusiveBetween(MinDate, MaxDate).When(r => r.ValidTo is not null)
            .WithMessage("תאריך הסיום חייב להיות בין 2020 ל-2100.");
        RuleFor(r => r.ValidTo)
            .GreaterThanOrEqualTo(r => r.ValidFrom).When(r => r.ValidFrom is not null && r.ValidTo is not null)
            .WithMessage("תאריך הסיום מוקדם מתאריך ההתחלה.");
        RuleFor(r => r.UsageLimit).InclusiveBetween(1, 1_000_000).WithMessage("המכסה חייבת להיות בין 1 ל-1,000,000.");
        RuleFor(r => r.RowVersion).OptionalRowVersion();
    }

    /// <summary>סוג הקופון לפי שמו (בלי תלות באותיות גדולות, לא מספר), או null.</summary>
    public static CouponType? ParseType(string? value) =>
        Enum.TryParse<CouponType>(value, ignoreCase: true, out var type) && Enum.IsDefined(type) && !int.TryParse(value, out _)
            ? type
            : null;

    /// <summary>אותיות גדולות באנגלית וספרות, ומקפים בודדים ביניהן; 4 עד 30 תווים (קשה יותר לנחש).</summary>
    [GeneratedRegex("^(?=.{4,30}$)[A-Z0-9]+(-[A-Z0-9]+)*$")]
    private static partial Regex CodePattern();
}
