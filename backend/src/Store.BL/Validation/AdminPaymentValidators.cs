using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Payments;

namespace Store.BL.Validation;

/// <summary>בדיקת פרמטרי רשימת התשלומים לטיפול: דפדוף ומצב מוכר.</summary>
public sealed class AdminPaymentQueryParametersValidator : PagedQueryValidator<AdminPaymentQueryParameters>
{
    public static readonly string[] States = ["open", "resolved", "all"];

    /// <summary>עד 100 עסקאות בעמוד; state מהרשימה או ריק.</summary>
    public AdminPaymentQueryParametersValidator() : base(AdminPaymentQueryParameters.MaxPageSize)
    {
        RuleFor(q => q.State)
            .Must(s => s is null || States.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"מצב לא מוכר. אפשר: {string.Join(", ", States)}.");
    }
}

/// <summary>בדיקת סגירת התראה על עסקה.</summary>
public sealed class ResolvePaymentRequestValidator : AbstractValidator<ResolvePaymentRequest>
{
    /// <summary>אורך העמודה ResolutionNote במסד.</summary>
    public const int MaxNoteLength = 500;

    /// <summary>RowVersion תקין; הערה רשות, עד 500 תווים.</summary>
    public ResolvePaymentRequestValidator()
    {
        RuleFor(r => r.RowVersion)
            .Must(v => RowVersions.Decode(v) is not null)
            .WithMessage("חסר RowVersion תקין. יש לטעון את העסקה מחדש.");

        RuleFor(r => r.Note)
            .MaximumLength(MaxNoteLength)
            .WithMessage($"ההערה ארוכה מדי (עד {MaxNoteLength} תווים).");
    }
}
