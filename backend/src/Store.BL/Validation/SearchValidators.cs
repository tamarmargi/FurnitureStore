using FluentValidation;
using Store.BL.Dtos.Catalog;

namespace Store.BL.Validation;

/// <summary>כללים משותפים לטקסט חיפוש, כדי שהרשימה וההשלמה יבדקו אותו דבר.</summary>
internal static class SearchRules
{
    public const int MaxLength = 100;

    /// <summary>עד 100 תווים, ולפחות אות או ספרה אחת (אחרת אין מה לחפש).</summary>
    public static IRuleBuilderOptions<T, string?> ValidSearchText<T>(this IRuleBuilder<T, string?> rule) => rule
        .MaximumLength(MaxLength).WithMessage($"טקסט החיפוש ארוך מדי (עד {MaxLength} תווים).")
        .Must(q => q!.Any(char.IsLetterOrDigit)).WithMessage("טקסט החיפוש צריך לכלול לפחות אות או ספרה.");
}

/// <summary>בדיקת פרמטר ההשלמה האוטומטית (R2).</summary>
public sealed class SuggestQueryValidator : AbstractValidator<SuggestQuery>
{
    /// <summary>לפחות 2 תווים (בלי רווחים בקצוות), עד 100, ולפחות אות או ספרה.</summary>
    public SuggestQueryValidator()
    {
        RuleFor(q => q.Q)
            .Must(q => q is not null && q.Trim().Length >= SuggestQuery.MinLength)
            .WithMessage($"יש להקליד לפחות {SuggestQuery.MinLength} תווים.")
            .DependentRules(() => RuleFor(q => q.Q).ValidSearchText());
    }
}
