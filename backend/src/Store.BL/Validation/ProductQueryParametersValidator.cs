using System.Text.RegularExpressions;
using FluentValidation;
using Store.BL.Dtos.Catalog;

namespace Store.BL.Validation;

/// <summary>
/// בדיקת פרמטרי רשימת המוצרים (R1): עד 48 בעמוד, מיון וכיוון מרשימה סגורה, טווח מחיר תקין, ומסנני מאפיינים בפורמט הנכון.
/// בדיקה שהקטגוריה, המאפיינים והמותגים קיימים נעשית בשירות, כי היא דורשת את המסד.
/// </summary>
public sealed partial class ProductQueryParametersValidator : PagedQueryValidator<ProductQueryParameters>
{
    public const int MaxAttrFilters = 30;
    public const int MaxBrands = 20;
    public const decimal MaxPrice = 99_999_999.99m;
    public static readonly string[] Sorts = ["recommended", "bestSelling", "price", "newest", "relevance"];
    public static readonly string[] Directions = ["asc", "desc"];

    /// <summary>מגדיר את הכללים, עם עד 48 מוצרים בעמוד.</summary>
    public ProductQueryParametersValidator() : base(ProductQueryParameters.MaxPageSize)
    {
        RuleFor(q => q.Sort)
            .Must(s => s is null || Sorts.Contains(s))
            .WithMessage($"מיון לא מוכר. אפשר: {string.Join(", ", Sorts)}.");

        RuleFor(q => q.Dir)
            .Must(d => d is null || Directions.Contains(d))
            .WithMessage("כיוון המיון הוא asc או desc.");

        RuleFor(q => q.Q).ValidSearchText().When(q => !string.IsNullOrWhiteSpace(q.Q));

        RuleFor(q => q.Category)
            .MaximumLength(600)
            .Matches("^[a-z0-9-]+(/[a-z0-9-]+)*$").When(q => q.Category is not null)
            .WithMessage("נתיב הקטגוריה אינו תקין.");

        // הגבול העליון והדיוק תואמים לעמודות המחיר (decimal(10,2)). ערך גדול יותר היה נכשל במסד ומחזיר 500.
        RuleFor(q => q.PriceMin)
            .GreaterThanOrEqualTo(0).WithMessage("המחיר המינימלי לא יכול להיות שלילי.")
            .LessThanOrEqualTo(MaxPrice).WithMessage("המחיר המינימלי גדול מדי.")
            .PrecisionScale(10, 2, true).WithMessage("המחיר יכול לכלול עד 2 ספרות אחרי הנקודה.");
        RuleFor(q => q.PriceMax)
            .GreaterThanOrEqualTo(0).WithMessage("המחיר המקסימלי לא יכול להיות שלילי.")
            .LessThanOrEqualTo(MaxPrice).WithMessage("המחיר המקסימלי גדול מדי.")
            .PrecisionScale(10, 2, true).WithMessage("המחיר יכול לכלול עד 2 ספרות אחרי הנקודה.");
        RuleFor(q => q)
            .Must(q => q.PriceMin is null || q.PriceMax is null || q.PriceMin <= q.PriceMax)
            .OverridePropertyName(nameof(ProductQueryParameters.PriceMax))
            .WithMessage("טווח המחיר הפוך: המינימום גדול מהמקסימום.");

        // השגיאות חוזרות תחת השם Attr (כמו בפרמטר), ולא תחת AttrTokens או Attr[0].
        RuleFor(q => q.AttrTokens)
            .Must(t => t.Count() <= MaxAttrFilters)
            .OverridePropertyName(nameof(ProductQueryParameters.Attr))
            .WithMessage($"אפשר עד {MaxAttrFilters} מסנני מאפיינים.");
        RuleFor(q => q.AttrTokens)
            .Must(tokens => tokens.All(token => AttrPattern().IsMatch(token) && token.Split(':')[1] != "-"))
            .OverridePropertyName(nameof(ProductQueryParameters.Attr))
            .WithMessage("מסנן מאפיין לא תקין. הפורמט: קוד:ערך, למשל color:12, sofa_bed:true או firmness:3-6.");

        RuleFor(q => q.Brand)
            .Must(b => b.Count <= MaxBrands)
            .WithMessage($"אפשר עד {MaxBrands} מותגים.");
        RuleForEach(q => q.Brand).GreaterThan(0).WithMessage("מזהה מותג לא תקין.");
    }

    // קוד:מספר | קוד:true/false | קוד:מינימום-מקסימום (אחד הצדדים יכול להיות ריק).
    [GeneratedRegex(@"^[a-z0-9_]{1,100}:(\d{1,9}|true|false|\d{0,7}(\.\d{1,3})?-\d{0,7}(\.\d{1,3})?)$")]
    private static partial Regex AttrPattern();
}
