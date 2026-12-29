using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Account;

namespace Store.BL.Validation;

/// <summary>כללים משותפים לשדות חשבון, כדי שאותו שדה ייבדק אותו דבר בכל הטפסים.</summary>
internal static class AccountRules
{
    public const int MinPasswordLength = 8;

    /// <summary>מייל חובה, בפורמט תקין ועד 256 תווים.</summary>
    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("יש להזין כתובת מייל.")
        .MaximumLength(256).WithMessage("כתובת המייל ארוכה מדי.")
        .EmailAddress().WithMessage("כתובת המייל אינה תקינה.");

    /// <summary>סיסמה באורך 8 עד 100 תווים, עם ספרה אחת לפחות (בדיקה מלאה גם ב-Identity).</summary>
    public static IRuleBuilderOptions<T, string> ValidNewPassword<T>(this IRuleBuilder<T, string> rule) => rule
        .NotEmpty().WithMessage("יש להזין סיסמה.")
        .MinimumLength(MinPasswordLength).WithMessage($"הסיסמה חייבת להכיל לפחות {MinPasswordLength} תווים.")
        .MaximumLength(100).WithMessage("הסיסמה ארוכה מדי.")
        .Matches(@"\d").WithMessage("הסיסמה חייבת להכיל לפחות ספרה אחת.");
}

/// <summary>בדיקת טופס ההרשמה.</summary>
public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    /// <summary>שם, מייל וסיסמה חובה. טלפון, אם הוזן, חייב להיות טלפון ישראלי.</summary>
    public RegisterRequestValidator()
    {
        RuleFor(r => r.FullName)
            .NotEmpty().WithMessage("יש להזין שם מלא.")
            .MaximumLength(200).WithMessage("השם ארוך מדי.");
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.Password).ValidNewPassword();
        RuleFor(r => r.Phone)
            .Must(p => PhoneNumbers.Normalize(p) is not null)
            .When(r => !string.IsNullOrWhiteSpace(r.Phone))
            .WithMessage("מספר הטלפון אינו תקין.");
        RuleFor(r => r.TurnstileToken).MaximumLength(2048).WithMessage("טוקן לא תקין.");
    }
}

/// <summary>בדיקת טופס ההתחברות.</summary>
public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    /// <summary>מייל וסיסמה חובה. לא בודקים כאן את כללי הסיסמה, כדי לא לחשוף אותם בהתחברות.</summary>
    public LoginRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.Password).NotEmpty().WithMessage("יש להזין סיסמה.").MaximumLength(100);
        RuleFor(r => r.TurnstileToken).MaximumLength(2048).WithMessage("טוקן לא תקין.");
    }
}

/// <summary>בדיקת קוד האימות.</summary>
public sealed class TwoFactorRequestValidator : AbstractValidator<TwoFactorRequest>
{
    /// <summary>הקוד הוא 6 ספרות בדיוק (0-9 בלבד, בלי ירידת שורה בסוף).</summary>
    public TwoFactorRequestValidator()
    {
        RuleFor(r => r.Code)
            .NotEmpty().WithMessage("יש להזין את הקוד שנשלח במייל.")
            .Matches(@"^[0-9]{6}\z").WithMessage("הקוד הוא 6 ספרות.");
    }
}

/// <summary>בדיקת טופס "שכחתי סיסמה".</summary>
public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    /// <summary>מייל תקין חובה.</summary>
    public ForgotPasswordRequestValidator()
    {
        RuleFor(r => r.Email).ValidEmail();
    }
}

/// <summary>בדיקת טופס הסיסמה החדשה.</summary>
public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    /// <summary>מזהה משתמש וטוקן מהקישור, וסיסמה חדשה לפי הכללים.</summary>
    public ResetPasswordRequestValidator()
    {
        RuleFor(r => r.UserId).GreaterThan(0).WithMessage("הקישור אינו תקין.");
        RuleFor(r => r.Token).NotEmpty().WithMessage("הקישור אינו תקין.").MaximumLength(2000);
        RuleFor(r => r.NewPassword).ValidNewPassword();
    }
}

/// <summary>בדיקת טופס הוספת מנהל (T-48): שם ומייל.</summary>
public sealed class AddAdminUserRequestValidator : AbstractValidator<AddAdminUserRequest>
{
    /// <summary>שם של 2 עד 100 תווים ומייל תקין.</summary>
    public AddAdminUserRequestValidator()
    {
        RuleFor(r => r.FullName)
            .Must(n => !string.IsNullOrWhiteSpace(n) && n.Trim().Length >= 2).WithMessage("יש להזין שם.")
            .MaximumLength(100).WithMessage("השם ארוך מדי.");
        RuleFor(r => r.Email!).ValidEmail();
    }
}

/// <summary>בדיקת עדכון הפרטים באזור האישי: שם חובה, טלפון ישראלי אם הוזן.</summary>
public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    /// <summary>שם עד 200 תווים; טלפון תקין או ריק.</summary>
    public UpdateProfileRequestValidator()
    {
        RuleFor(r => r.FullName)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("יש להזין שם מלא.")
            .MaximumLength(200).WithMessage("השם ארוך מדי.");
        RuleFor(r => r.Phone)
            .Must(p => PhoneNumbers.Normalize(p) is not null)
            .When(r => !string.IsNullOrWhiteSpace(r.Phone))
            .WithMessage("מספר הטלפון אינו תקין.");
    }
}

/// <summary>בדיקת הכתובת השמורה: אותם כללים כמו בטופס הקופה.</summary>
public sealed class SaveAddressRequestValidator : AbstractValidator<SaveAddressRequest>
{
    /// <summary>עיר ורחוב חובה; אורכים כמו בעמודות.</summary>
    public SaveAddressRequestValidator()
    {
        RuleFor(r => r.City)
            .Must(c => !string.IsNullOrWhiteSpace(c)).WithMessage("יש להזין עיר.")
            .MaximumLength(100).WithMessage("שם העיר ארוך מדי.");
        RuleFor(r => r.Street)
            .Must(s => !string.IsNullOrWhiteSpace(s)).WithMessage("יש להזין רחוב ומספר בית.")
            .MaximumLength(200).WithMessage("הכתובת ארוכה מדי.");
        RuleFor(r => r.Floor).MaximumLength(20).WithMessage("הקומה ארוכה מדי.");
        RuleFor(r => r.Notes).MaximumLength(500).WithMessage("ההערות ארוכות מדי (עד 500 תווים).");
    }
}

/// <summary>בדיקת בקשה להחלפת מייל.</summary>
public sealed class RequestEmailChangeRequestValidator : AbstractValidator<RequestEmailChangeRequest>
{
    /// <summary>מייל חדש תקין.</summary>
    public RequestEmailChangeRequestValidator() => RuleFor(r => r.NewEmail!).ValidEmail();
}

/// <summary>בדיקת אישור החלפת מייל.</summary>
public sealed class ConfirmEmailChangeRequestValidator : AbstractValidator<ConfirmEmailChangeRequest>
{
    /// <summary>משתמש, מייל תקין וטוקן.</summary>
    public ConfirmEmailChangeRequestValidator()
    {
        RuleFor(r => r.UserId).GreaterThan(0).WithMessage("הקישור אינו תקין.");
        RuleFor(r => r.NewEmail!).ValidEmail();
        RuleFor(r => r.Token).Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("הקישור אינו תקין.")
            .MaximumLength(2048).WithMessage("הקישור אינו תקין.");
    }
}

/// <summary>מחיקת חשבון: חובה להזין סיסמה.</summary>
public sealed class DeleteAccountRequestValidator : AbstractValidator<DeleteAccountRequest>
{
    /// <summary>סיסמה לא ריקה, עד 100 תווים כמו בהתחברות.</summary>
    public DeleteAccountRequestValidator() =>
        RuleFor(r => r.Password).NotEmpty().WithMessage("יש להזין סיסמה.").MaximumLength(100);
}
