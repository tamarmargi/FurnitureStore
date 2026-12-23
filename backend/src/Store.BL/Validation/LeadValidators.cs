using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Leads;

namespace Store.BL.Validation;

/// <summary>בדיקת טפסי הפניות (F10, F11, F23). האורכים זהים לעמודות בטבלת הפניות.</summary>
public sealed class CreateLeadRequestValidator : AbstractValidator<CreateLeadRequest>
{
    public const int MaxMessageLength = 2000;
    public const int MaxOptions = 10;
    public const int MaxOptionLength = 100;

    /// <summary>
    /// סוג מוכר; שם ומייל חובה; טלפון רשות, ואם נשלח — ישראלי תקין (D71); אישור יצירת קשר חובה; ולפי הסוג: מוצר ושאלה, מוצר ועיר, או הודעה
    /// בלי מוצר. עד 10 בחירות מעמוד המוצר, כל אחת עד 100 תווים.
    /// </summary>
    public CreateLeadRequestValidator()
    {
        RuleFor(r => r.Type)
            .Must(t => t is LeadTypes.Question or LeadTypes.Quote or LeadTypes.Contact)
            .WithMessage("סוג פנייה לא מוכר.");
        RuleFor(r => r.Name).Required("שם", 200);
        RuleFor(r => r.Phone)
            .Must(p => PhoneNumbers.Normalize(p) is not null)
            .When(r => !string.IsNullOrWhiteSpace(r.Phone))
            .WithMessage("יש להזין מספר טלפון תקין.");
        RuleFor(r => r.Email!)
            .Cascade(CascadeMode.Stop)
            .Must(e => !string.IsNullOrWhiteSpace(e)).WithMessage("יש להזין מייל.")
            .MaximumLength(256).WithMessage("כתובת המייל ארוכה מדי.")
            .EmailAddress().WithMessage("כתובת המייל אינה תקינה.");
        RuleFor(r => r.Consent).Equal(true).WithMessage("יש לאשר שימוש בפרטים לצורך יצירת קשר.");
        RuleFor(r => r.Message).MaximumLength(MaxMessageLength).WithMessage($"ההודעה ארוכה מדי (עד {MaxMessageLength} תווים).");
        RuleFor(r => r.City).MaximumLength(100).WithMessage("שם העיר ארוך מדי.");
        RuleFor(r => r.DesiredDimensions).MaximumLength(200).WithMessage("המידות ארוכות מדי (עד 200 תווים).");
        RuleFor(r => r.TurnstileToken).MaximumLength(2048).WithMessage("טוקן לא תקין.");

        When(r => r.Type is LeadTypes.Question or LeadTypes.Quote, () =>
        {
            RuleFor(r => r.ProductId).NotNull().WithMessage("חסר המוצר שהפנייה עליו.");
        });
        When(r => r.Type == LeadTypes.Question, () =>
        {
            RuleFor(r => r.Message).Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("יש לכתוב את השאלה.");
        });
        When(r => r.Type == LeadTypes.Quote, () =>
        {
            RuleFor(r => r.City).Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage("יש להזין עיר.");
        });
        When(r => r.Type == LeadTypes.Contact, () =>
        {
            RuleFor(r => r.Message).Must(m => !string.IsNullOrWhiteSpace(m)).WithMessage("יש לכתוב הודעה.");
            RuleFor(r => r.ProductId).Null().WithMessage("פניית צור קשר אינה על מוצר.");
        });

        RuleFor(r => r.Options)
            .Cascade(CascadeMode.Stop)
            .Must(o => o is null || o.Count <= MaxOptions).WithMessage($"עד {MaxOptions} בחירות.")
            .Must(o => o is null || o.All(p => p.Key.Length <= MaxOptionLength && (p.Value?.Length ?? 0) <= MaxOptionLength))
            .WithMessage($"כל בחירה עד {MaxOptionLength} תווים.")
            .Must(o => o is null || (o.Keys.All(k => !string.IsNullOrWhiteSpace(k))
                                     && o.Keys.Select(k => k.Trim()).Distinct().Count() == o.Count))
            .WithMessage("שם בחירה ריק או כפול.")
            .Must(o => o is null || o.Count > MaxOptions || (LeadSnapshot.Serialize(LeadSnapshot.Clean(o))?.Length ?? 0) <= LeadSnapshot.MaxLength)
            .WithMessage("הבחירות ארוכות מדי.");
        RuleFor(r => r.Options)
            .Must(o => o is null || o.Count == 0)
            .When(r => r.ProductId is null)
            .WithMessage("בחירות נשלחות רק עם מוצר.");
    }
}
