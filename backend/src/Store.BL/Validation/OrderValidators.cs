using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Orders;

namespace Store.BL.Validation;

/// <summary>בדיקת טופס הקופה (F16). האורכים זהים לעמודות בטבלת ההזמנות.</summary>
public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    /// <summary>שם, טלפון ישראלי, מייל, עיר ורחוב חובה; קומה והערות רשות; ואישור התקנון חובה.</summary>
    public CreateOrderRequestValidator()
    {
        RuleFor(r => r.FirstName).Required("שם פרטי", 100);
        RuleFor(r => r.LastName).Required("שם משפחה", 100);
        RuleFor(r => r.Phone)
            .Must(p => PhoneNumbers.Normalize(p) is not null)
            .WithMessage("יש להזין מספר טלפון תקין.");
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.City).Required("עיר", 100);
        RuleFor(r => r.Street).Required("רחוב ומספר", 200);
        RuleFor(r => r.Floor).MaximumLength(20).WithMessage("הקומה ארוכה מדי.");
        RuleFor(r => r.DeliveryNotes).MaximumLength(500).WithMessage("ההערות למוביל ארוכות מדי (עד 500 תווים).");
        RuleFor(r => r.AcceptTerms).Equal(true).WithMessage("יש לאשר את התקנון ומדיניות הביטולים.");
    }
}

/// <summary>כללים לשדות טקסט בטופס הקופה.</summary>
internal static class OrderRules
{
    /// <summary>שדה חובה (לא רק רווחים) עד maxLength תווים, עם הודעה לפי שם השדה.</summary>
    public static IRuleBuilderOptions<T, string> Required<T>(this IRuleBuilder<T, string> rule, string label, int maxLength) => rule
        .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage($"יש להזין {label}.")
        .MaximumLength(maxLength).WithMessage($"השדה {label} ארוך מדי.");
}
