using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Cart;

namespace Store.BL.Validation;

/// <summary>בדיקת בקשת הוספה לסל, לפני שפונים למסד.</summary>
public sealed class AddCartItemRequestValidator : AbstractValidator<AddCartItemRequest>
{
    private const int MaxSelections = 20;

    /// <summary>וריאציה, כמות בין 1 ל-99, ולכל היותר 20 תוספות ו-20 אפשרויות.</summary>
    public AddCartItemRequestValidator()
    {
        RuleFor(r => r.VariantId).GreaterThan(0).WithMessage("יש לבחור מוצר.");
        RuleFor(r => r.Quantity).ValidCartQuantity();
        // Stop: a JSON null replaces the default empty list, and Must would then throw.
        RuleFor(r => r.AddonIds).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("רשימת התוספות חסרה.")
            .Must(ids => ids.Count <= MaxSelections).WithMessage("יותר מדי תוספות.");
        RuleFor(r => r.PriceOptionIds).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("רשימת האפשרויות חסרה.")
            .Must(ids => ids.Count <= MaxSelections).WithMessage("יותר מדי אפשרויות.");
    }
}

/// <summary>בדיקת שינוי כמות בשורה.</summary>
public sealed class UpdateCartItemRequestValidator : AbstractValidator<UpdateCartItemRequest>
{
    /// <summary>כמות בין 1 ל-99. הסרה היא פעולה נפרדת (DELETE).</summary>
    public UpdateCartItemRequestValidator()
    {
        RuleFor(r => r.Quantity).ValidCartQuantity();
    }
}

/// <summary>כלל הכמות המשותף להוספה ולעדכון.</summary>
internal static class CartRules
{
    /// <summary>בין 1 ל-CartLimits.MaxQuantity.</summary>
    public static IRuleBuilderOptions<T, int> ValidCartQuantity<T>(this IRuleBuilder<T, int> rule) => rule
        .InclusiveBetween(1, CartLimits.MaxQuantity)
        .WithMessage($"הכמות צריכה להיות בין 1 ל-{CartLimits.MaxQuantity}.");
}
