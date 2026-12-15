using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Products;
using Store.DAL.Entities;

namespace Store.BL.Validation;

/// <summary>בדיקת פרמטרי רשימת המוצרים בניהול: דפדוף, סטטוסים, מלאי, מיון וחיפוש.</summary>
public sealed class AdminProductQueryParametersValidator : PagedQueryValidator<AdminProductQueryParameters>
{
    public static readonly string[] Sorts = ["updatedAt", "createdAt", "name", "sku", "price"];
    public static readonly string[] StockValues = ["inStock", "outOfStock"];

    /// <summary>עד 100 מוצרים בעמוד; סטטוס, מלאי, מיון וכיוון מהרשימות.</summary>
    public AdminProductQueryParametersValidator() : base(AdminProductQueryParameters.MaxPageSize)
    {
        RuleForEach(q => q.Status)
            .Must(s => ParseStatus(s) is not null)
            .WithMessage("סטטוס לא מוכר. אפשר: Draft, Published, Hidden.");
        RuleFor(q => q.Stock)
            .Must(s => s is null || StockValues.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage("ערך מלאי לא מוכר. אפשר: inStock, outOfStock.");
        RuleFor(q => q.Sort)
            .Must(s => s is null || Sorts.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"מיון לא מוכר. אפשר: {string.Join(", ", Sorts)}.");
        RuleFor(q => q.Dir)
            .Must(d => d is null || d.Equals("asc", StringComparison.OrdinalIgnoreCase) || d.Equals("desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("כיוון המיון חייב להיות asc או desc.");
        RuleFor(q => q.CategoryId).GreaterThan(0).When(q => q.CategoryId is not null).WithMessage("קטגוריה לא תקינה.");
        RuleFor(q => q.Q).MaximumLength(100).WithMessage("טקסט החיפוש ארוך מדי.");
    }

    /// <summary>הסטטוס לפי שמו (בלי תלות באותיות גדולות), או null.</summary>
    public static ProductStatus? ParseStatus(string? value) =>
        Enum.TryParse<ProductStatus>(value, ignoreCase: true, out var status) && Enum.IsDefined(status) &&
        !int.TryParse(value, out _) ? status : null;
}

/// <summary>
/// בדיקת פעולת Bulk על מוצרים (R8): 1 עד 100 מוצרים שונים, פעולה מוכרת, אחוז בטווח לשינוי מחיר ולמבצע, וקטגוריה
/// לפעולות קטגוריה.
/// </summary>
public sealed class BulkProductActionRequestValidator : AbstractValidator<BulkProductActionRequest>
{
    public const int MaxItems = 100;

    /// <summary>הכללים לבקשה כולה; ההתאמה לכל מוצר נבדקת בשירות (תוצאה לכל פריט).</summary>
    public BulkProductActionRequestValidator()
    {
        RuleFor(r => r.Action)
            .Must(a => BulkProductActions.All.Contains(a))
            .WithMessage($"פעולה לא מוכרת. אפשר: {string.Join(", ", BulkProductActions.All)}.");
        RuleFor(r => r.Items)
            .NotEmpty().WithMessage("לא נבחרו מוצרים.")
            .Must(i => i is null || i.Count <= MaxItems).WithMessage($"אפשר עד {MaxItems} מוצרים בפעולה אחת.")
            .Must(i => i is null || i.All(x => x is not null)).WithMessage("מוצר ריק ברשימה.")
            .Must(i => i is null || i.Where(x => x is not null).Select(x => x.Id).Distinct().Count() == i.Count(x => x is not null))
            .WithMessage("מוצר מופיע פעמיים.");
        RuleForEach(r => r.Items)
            .Must(i => i is null || RowVersions.Decode(i.RowVersion) is not null)
            .WithMessage("חסר RowVersion תקין. יש לטעון את הרשימה מחדש.");

        When(r => r.Action == BulkProductActions.ChangePrice, () =>
            RuleFor(r => r.Percent)
                .NotNull().WithMessage("חסר אחוז השינוי.")
                .InclusiveBetween(-90m, 500m).WithMessage("שינוי המחיר חייב להיות בין ‎-90% ל-500%.")
                .NotEqual(0m).WithMessage("שינוי של 0% לא משנה כלום."));
        When(r => r.Action == BulkProductActions.SetSale, () =>
            RuleFor(r => r.Percent)
                .NotNull().WithMessage("חסר אחוז ההנחה.")
                .InclusiveBetween(1m, 95m).WithMessage("אחוז ההנחה חייב להיות בין 1 ל-95."));
        When(r => r.Action is not (BulkProductActions.ChangePrice or BulkProductActions.SetSale), () =>
            RuleFor(r => r.Percent).Null().WithMessage("אחוז מתאים רק לשינוי מחיר ולמבצע."));

        When(r => r.Action is BulkProductActions.AddCategory or BulkProductActions.RemoveCategory or BulkProductActions.MoveCategory,
            () => RuleFor(r => r.CategoryId).NotNull().WithMessage("לא נבחרה קטגוריה.").GreaterThan(0).WithMessage("קטגוריה לא תקינה."))
            .Otherwise(() => RuleFor(r => r.CategoryId).Null().WithMessage("קטגוריה מתאימה רק לפעולות קטגוריה."));
    }
}
