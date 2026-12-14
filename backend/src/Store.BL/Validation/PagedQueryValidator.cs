using FluentValidation;
using Store.BL.Dtos.Common;

namespace Store.BL.Validation;

/// <summary>
/// בסיס ל-Validators של רשימות: מספר עמוד חיובי וגודל עמוד מוגבל, כדי שאי אפשר יהיה לבקש את כל הטבלה בבת אחת.
/// </summary>
public abstract class PagedQueryValidator<T> : AbstractValidator<T> where T : PagedQuery
{
    /// <summary>מגדיר את כללי הדפדוף עם גודל העמוד המקסימלי של הרשימה הזו.</summary>
    protected PagedQueryValidator(int maxPageSize)
    {
        // גבול עליון מונע גלישה של Skip (עמוד × גודל) למספר שלילי, שהיה מגיע למסד כ-OFFSET שגוי.
        RuleFor(q => q.Page)
            .InclusiveBetween(1, PagedQuery.MaxPage)
            .WithMessage($"מספר העמוד חייב להיות בין 1 ל-{PagedQuery.MaxPage}.");

        RuleFor(q => q.PageSize)
            .InclusiveBetween(1, maxPageSize)
            .WithMessage($"גודל העמוד חייב להיות בין 1 ל-{maxPageSize}.");
    }
}
