using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Content;
using Store.BL.Services.Email;

namespace Store.BL.Validation;

/// <summary>בדיקת פרטי החנות: כתובת, טלפון ישראלי או מספר כוכבית, מייל אחד תקין, שעות פתיחה, ועד 20 תמונות עם קישור בטוח.</summary>
public sealed class UpdateStoreDetailsRequestValidator : AbstractValidator<UpdateStoreDetailsRequest>
{
    public const int MaxShowroomImages = 20;
    public const int MaxOpeningHoursLength = 500;

    /// <summary>הכול רשות (אפשר למלא בהדרגה), אבל מה שנשלח חייב להיות תקין.</summary>
    public UpdateStoreDetailsRequestValidator()
    {
        RuleFor(r => r.RowVersion).OptionalRowVersion();
        RuleFor(r => r.Address).MaximumLength(200).WithMessage("הכתובת ארוכה מדי (עד 200 תווים).");
        RuleFor(r => r.Phone)
            .Must(p => PhoneNumbers.Normalize(p) is not null || System.Text.RegularExpressions.Regex.IsMatch(p!.Trim(), @"^\*\d{4}$"))
            .When(r => !string.IsNullOrWhiteSpace(r.Phone))
            .WithMessage("מספר טלפון לא תקין.");
        RuleFor(r => r.Email!)
            .MaximumLength(256).WithMessage("כתובת המייל ארוכה מדי.")
            .EmailAddress().WithMessage("כתובת המייל אינה תקינה.")
            // כתובת אחת בלבד, שתעבוד גם כקישור mailto בתחתית המיילים (D71).
            .Must(EmailTemplates.IsSafeMailAddress).WithMessage("כתובת המייל אינה תקינה. יש להזין כתובת אחת, בלי רווחים או סימנים.")
            .When(r => !string.IsNullOrWhiteSpace(r.Email));
        RuleFor(r => r.OpeningHours)
            .MaximumLength(MaxOpeningHoursLength)
            .WithMessage($"שעות הפתיחה ארוכות מדי (עד {MaxOpeningHoursLength} תווים).");
        RuleFor(r => r.ShowroomImages)
            .Must(i => i is null || i.Count <= MaxShowroomImages)
            .WithMessage($"אפשר עד {MaxShowroomImages} תמונות.");
        RuleForEach(r => r.ShowroomImages).SafeUrl("קישור התמונה");
    }
}

/// <summary>בדיקת הפס העליון: עד 10 הודעות, כל אחת עם טקסט קצר וקישור בטוח (רשות).</summary>
public sealed class UpdateTopBarRequestValidator : AbstractValidator<UpdateTopBarRequest>
{
    public const int MaxMessages = 10;
    public const int MaxTextLength = 150;

    /// <summary>רשימה (יכולה להיות ריקה) בלי פריטים ריקים.</summary>
    public UpdateTopBarRequestValidator()
    {
        RuleFor(r => r.RowVersion).OptionalRowVersion();
        RuleFor(r => r.Messages)
            .NotNull().WithMessage("חסרה רשימת ההודעות.")
            .Must(m => m is null || m.Count <= MaxMessages).WithMessage($"אפשר עד {MaxMessages} הודעות.");
        RuleForEach(r => r.Messages)
            .NotNull().WithMessage("הודעה ריקה.")
            .ChildRules(m =>
            {
                m.RuleFor(x => x.Text)
                    .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("חסר טקסט להודעה.")
                    .MaximumLength(MaxTextLength).WithMessage($"ההודעה ארוכה מדי (עד {MaxTextLength} תווים).");
                m.RuleFor(x => x.LinkUrl).SafeUrl("הקישור").When(x => !string.IsNullOrEmpty(x.LinkUrl));
            });
    }
}

/// <summary>בדיקת באנר: שתי תמונות חובה, טקסטים קצרים, קישורים בטוחים, כפתור רק עם קישור, ותאריכים בסדר הנכון.</summary>
public sealed class SaveBannerRequestValidator : AbstractValidator<SaveBannerRequest>
{
    /// <summary>RowVersion נבדק רק אם נשלח; השירות דורש אותו בעדכון.</summary>
    public SaveBannerRequestValidator()
    {
        RuleFor(r => r.RowVersion).OptionalRowVersion();
        RuleFor(r => r.Title).MaximumLength(200).WithMessage("הכותרת ארוכה מדי (עד 200 תווים).");
        RuleFor(r => r.Text).MaximumLength(500).WithMessage("הטקסט ארוך מדי (עד 500 תווים).");
        RuleFor(r => r.ButtonText).MaximumLength(100).WithMessage("טקסט הכפתור ארוך מדי (עד 100 תווים).");
        RuleFor(r => r.LinkUrl).SafeUrl("הקישור").When(r => !string.IsNullOrEmpty(r.LinkUrl));
        RuleFor(r => r.LinkUrl)
            .NotEmpty().When(r => !string.IsNullOrWhiteSpace(r.ButtonText))
            .WithMessage("כפתור צריך קישור.");
        RuleFor(r => r.DesktopImageUrl).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("חסרה תמונה למחשב.").SafeUrl("קישור התמונה למחשב");
        RuleFor(r => r.MobileImageUrl).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("חסרה תמונה למובייל.").SafeUrl("קישור התמונה למובייל");
        RuleFor(r => r.SortOrder).InclusiveBetween(0, 10_000).WithMessage("הסדר חייב להיות בין 0 ל-10,000.");
        RuleFor(r => r.StartsOn).Must(BeReasonableDate).WithMessage("התאריך מחוץ לטווח.");
        RuleFor(r => r.EndsOn).Must(BeReasonableDate).WithMessage("התאריך מחוץ לטווח.");
        RuleFor(r => r)
            .Must(r => r.StartsOn is null || r.EndsOn is null || r.StartsOn <= r.EndsOn)
            .WithName(nameof(SaveBannerRequest.EndsOn))
            .WithMessage("תאריך הסיום לפני תאריך ההתחלה.");
    }

    /// <summary>מ-2020 ועד 5 שנים קדימה, כדי שההמרה לשעון ישראל לא תחרוג מטווח התאריכים.</summary>
    private static bool BeReasonableDate(DateOnly? date) =>
        date is null || (date >= new DateOnly(2020, 1, 1) && date <= IsraelTime.Today().AddYears(5));
}

/// <summary>בדיקת עמוד תוכן: כותרת חובה, תוכן עד 100,000 תווים, שדות SEO באורך העמודות.</summary>
public sealed class UpdateContentPageRequestValidator : AbstractValidator<UpdateContentPageRequest>
{
    public const int MaxHtmlLength = 100_000;

    /// <summary>RowVersion חובה (העמודים קיימים תמיד).</summary>
    public UpdateContentPageRequestValidator()
    {
        RuleFor(r => r.RowVersion)
            .Must(v => RowVersions.Decode(v) is not null)
            .WithMessage("חסר RowVersion תקין. יש לטעון את העמוד מחדש.");
        RuleFor(r => r.Title)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("חסרה כותרת.")
            .MaximumLength(200).WithMessage("הכותרת ארוכה מדי (עד 200 תווים).");
        RuleFor(r => r.Html).MaximumLength(MaxHtmlLength).WithMessage("התוכן ארוך מדי.");
        RuleFor(r => r.SeoTitle).MaximumLength(200).WithMessage("כותרת ה-SEO ארוכה מדי (עד 200 תווים).");
        RuleFor(r => r.SeoDescription).MaximumLength(500).WithMessage("תיאור ה-SEO ארוך מדי (עד 500 תווים).");
    }
}

/// <summary>כללים משותפים לממשק התוכן.</summary>
internal static class ContentRuleExtensions
{
    /// <summary>קישור בטוח (https או נתיב פנימי), עד 500 תווים.</summary>
    public static IRuleBuilderOptions<T, string?> SafeUrl<T>(this IRuleBuilder<T, string?> rule, string label) => rule
        .MaximumLength(500).WithMessage($"{label} ארוך מדי (עד 500 תווים).")
        .Must(ContentRules.IsSafeUrl).WithMessage($"{label} חייב להתחיל ב-https:// או ב-/.");

    /// <summary>RowVersion רשות: אם נשלח, Base64 של 8 בתים.</summary>
    public static IRuleBuilderOptions<T, string?> OptionalRowVersion<T>(this IRuleBuilder<T, string?> rule) => rule
        .Must(v => v is null || RowVersions.Decode(v) is not null)
        .WithMessage("RowVersion לא תקין. יש לטעון מחדש.");
}
