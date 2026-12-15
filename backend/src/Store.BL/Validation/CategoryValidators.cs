using System.Text.RegularExpressions;
using FluentValidation;
using Store.BL.Domain;
using Store.BL.Dtos.Categories;

namespace Store.BL.Validation;

/// <summary>
/// בדיקת קטגוריה: שם וכתובת חובה, כתובת באותיות לועזיות קטנות, ספרות ומקפים (D25), קישורי תמונה בטוחים, ואורכים לפי
/// העמודות. עומק העץ, העברה לתוך עצמה וכתובת תפוסה נבדקים בשירות מול העץ (422).
/// </summary>
public sealed partial class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    /// <summary>הכללים לכל שדה.</summary>
    public SaveCategoryRequestValidator()
    {
        RuleFor(r => r.RowVersion).OptionalRowVersion();
        RuleFor(r => r.ParentId).GreaterThan(0).When(r => r.ParentId is not null).WithMessage("קטגוריית אב לא תקינה.");
        RuleFor(r => r.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("חסר שם.")
            .MaximumLength(200).WithMessage("השם ארוך מדי (עד 200 תווים).");
        RuleFor(r => r.Slug)
            .Cascade(CascadeMode.Stop)
            .Must(s => !string.IsNullOrWhiteSpace(s)).WithMessage("חסרה כתובת.")
            // 3 רמות של 100 תווים נכנסות בכתובת של עד 500 תווים בטבלת ההפניות.
            .MaximumLength(CategoryTree.MaxSlugLength).WithMessage($"הכתובת ארוכה מדי (עד {CategoryTree.MaxSlugLength} תווים).")
            .Must(s => SlugPattern().IsMatch(s!.Trim().ToLowerInvariant()))
            .WithMessage("הכתובת יכולה להכיל רק אותיות באנגלית, ספרות ומקפים (למשל living-room).");
        RuleFor(r => r.ImageUrl).SafeUrl("קישור התמונה").When(r => !string.IsNullOrEmpty(r.ImageUrl));
        RuleFor(r => r.BannerUrl).SafeUrl("קישור הבאנר").When(r => !string.IsNullOrEmpty(r.BannerUrl));
        RuleFor(r => r.TopText).MaximumLength(2000).WithMessage("הטקסט העליון ארוך מדי (עד 2000 תווים).");
        RuleFor(r => r.SeoTitle).MaximumLength(200).WithMessage("כותרת ה-SEO ארוכה מדי (עד 200 תווים).");
        RuleFor(r => r.SeoDescription).MaximumLength(500).WithMessage("תיאור ה-SEO ארוך מדי (עד 500 תווים).");
        RuleFor(r => r.SortOrder).InclusiveBetween(0, 10_000).When(r => r.SortOrder is not null)
            .WithMessage("הסדר חייב להיות בין 0 ל-10,000.");
    }

    /// <summary>מילים באנגלית קטנה או ספרות, מופרדות במקף אחד.</summary>
    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex SlugPattern();
}

/// <summary>בדיקת סדר חדש: רשימה של עד 200 מזהים, בלי כפולים.</summary>
public sealed class ReorderCategoriesRequestValidator : AbstractValidator<ReorderCategoriesRequest>
{
    /// <summary>הרשימה חובה; ההתאמה לתתי-הקטגוריות בפועל נבדקת בשירות (409 אם העץ השתנה).</summary>
    public ReorderCategoriesRequestValidator()
    {
        RuleFor(r => r.Ids)
            .NotEmpty().WithMessage("חסרה רשימת הקטגוריות.")
            .Must(ids => ids is null || ids.Count <= 200).WithMessage("יותר מדי קטגוריות.")
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count).WithMessage("קטגוריה מופיעה פעמיים.");
    }
}
