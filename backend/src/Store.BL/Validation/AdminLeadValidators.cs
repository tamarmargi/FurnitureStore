using FluentValidation;
using Store.BL.Dtos.Leads;
using Store.DAL.Entities;

namespace Store.BL.Validation;

/// <summary>בדיקת פרמטרי רשימת הפניות בניהול.</summary>
public sealed class AdminLeadQueryParametersValidator : PagedQueryValidator<AdminLeadQueryParameters>
{
    public static readonly string[] Statuses = ["new", "inProgress", "closed"];
    public static readonly string[] Types = ["question", "quote", "contact"];

    /// <summary>עד 100 בעמוד; סטטוס וסוג מהרשימה; חיפוש עד 50 תווים.</summary>
    public AdminLeadQueryParametersValidator() : base(AdminLeadQueryParameters.MaxPageSize)
    {
        RuleFor(q => q.Status)
            .Must(s => s is null || Statuses.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage("סטטוס לא מוכר. אפשר: new, inProgress, closed.");
        RuleFor(q => q.Type)
            .Must(t => t is null || Types.Contains(t, StringComparer.OrdinalIgnoreCase))
            .WithMessage("סוג לא מוכר. אפשר: question, quote, contact.");
        RuleFor(q => q.Q).MaximumLength(50).WithMessage("טקסט החיפוש ארוך מדי.");
    }
}

/// <summary>בדיקת עדכון פנייה: סטטוס מהרשימה, ספאם כן/לא, הערה עד 2,000 תווים ו-RowVersion.</summary>
public sealed class UpdateLeadRequestValidator : AbstractValidator<UpdateLeadRequest>
{
    public const int MaxNoteLength = 2000;

    /// <summary>הכללים לכל שדה.</summary>
    public UpdateLeadRequestValidator()
    {
        RuleFor(r => r.Status)
            .Must(s => s is not null && Enum.GetNames<LeadStatus>().Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage("סטטוס לא מוכר. אפשר: New, InProgress, Closed.");
        RuleFor(r => r.IsSpam).NotNull().WithMessage("חסר סימון ספאם.");
        RuleFor(r => r.InternalNote).MaximumLength(MaxNoteLength).WithMessage($"ההערה ארוכה מדי (עד {MaxNoteLength} תווים).");
        RuleFor(r => r.RowVersion).OptionalRowVersion();
    }
}
