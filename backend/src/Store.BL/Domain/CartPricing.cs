using Store.BL.Dtos.Cart;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Domain;

/// <summary>
/// הקופון שבסל לחישוב: הנתונים שלו, הקטגוריות שהוא חל עליהן (הקטגוריה ותתי-הקטגוריות; null = כל החנות) והשעה עכשיו.
/// </summary>
public sealed record CartCoupon(CouponRow Row, IReadOnlySet<int>? CategoryScope, DateTime NowUtc);

/// <summary>מגבלות הסל.</summary>
public static class CartLimits
{
    /// <summary>הכמות המרבית בשורה, למוצר בייצור לפי הזמנה (במוצר עם מלאי, המלאי מגביל קודם).</summary>
    public const int MaxQuantity = 99;

    /// <summary>מספר השורות המרבי בסל, כדי שסל אחד לא יגדל בלי סוף.</summary>
    public const int MaxLines = 50;

    /// <summary>סל אורח נמחק אחרי 30 יום בלי שינוי.</summary>
    public static readonly TimeSpan GuestCartLifetime = TimeSpan.FromDays(30);
}

/// <summary>
/// חישוב הסל בשרת (R4): מחיר כל שורה מהווריאציה (מבצע לפי EffectivePriceOf), אפשרויות המחיר והתוספות; הובלה
/// = מחיר ההובלה של המוצר כפול הכמות (F30); ובדיקה שכל שורה עדיין אפשר לקנות. הכול כאן, בלי גישה למסד,
/// כדי שהחישוב ייבדק ב-Unit Tests.
/// </summary>
public static class CartPricing
{
    public const string ProductUnavailable = "ProductUnavailable";
    public const string OutOfStock = "OutOfStock";
    public const string QuantityUnavailable = "QuantityUnavailable";
    public const string OptionUnavailable = "OptionUnavailable";

    private static readonly Dictionary<string, string> IssueMessages = new()
    {
        [ProductUnavailable] = "המוצר אינו זמין עוד. יש להסיר אותו מהסל.",
        [OutOfStock] = "המוצר אזל מהמלאי. יש להסיר אותו מהסל.",
        [QuantityUnavailable] = "הכמות המבוקשת אינה זמינה במלאי. יש להקטין את הכמות.",
        [OptionUnavailable] = "אחת הבחירות במוצר אינה זמינה עוד. יש להסיר אותו ולבחור מחדש.",
    };

    /// <summary>מוצר שמוצג באתר ונמכר בקנייה ישירה: מפורסם, לא "מחיר לפי הצעה", ובקטגוריה מוצגת (כמו ברשימה).</summary>
    public static bool IsSellable(CartVariantRow variant, IReadOnlySet<int> visibleCategoryIds) =>
        variant.Status == ProductStatus.Published
        && variant.SaleType == SaleType.Purchase
        && variant.CategoryIds.Any(visibleCategoryIds.Contains);

    /// <summary>
    /// בודק את הבחירות: כל תוספת פעילה ושייכת למוצר, כל אפשרות מחיר זמינה ושייכת למוצר, ובדיוק ערך אחד לכל מאפיין
    /// שיש לו אפשרויות זמינות. מחזיר את שם השדה וההודעה לשגיאה הראשונה, או null כשהכול תקין.
    /// </summary>
    public static (string Field, string Message)? FindSelectionError(CartVariantRow variant, IReadOnlyCollection<int> addonIds,
        IReadOnlyCollection<int> priceOptionIds)
    {
        var activeAddons = variant.Addons.Where(a => a.IsActive).Select(a => a.Id).ToHashSet();
        if (addonIds.Distinct().Count() != addonIds.Count || !addonIds.All(activeAddons.Contains))
        {
            return (nameof(AddCartItemRequest.AddonIds), "אחת התוספות אינה זמינה למוצר הזה.");
        }

        var available = variant.PriceOptions.Where(o => o.IsAvailable).ToList();
        if (priceOptionIds.Distinct().Count() != priceOptionIds.Count
            || !priceOptionIds.All(id => available.Any(o => o.OptionId == id)))
        {
            return (nameof(AddCartItemRequest.PriceOptionIds), "אחת האפשרויות אינה זמינה למוצר הזה.");
        }

        foreach (var group in available.GroupBy(o => o.AttributeId))
        {
            var chosen = group.Count(o => priceOptionIds.Contains(o.OptionId));
            if (chosen != 1)
            {
                return (nameof(AddCartItemRequest.PriceOptionIds), $"יש לבחור {group.First().AttributeName} (אפשרות אחת).");
            }
        }

        return null;
    }

    /// <summary>
    /// מחשב את הסל. וריאציה שנמחקה מדולגת (השורות שלה נמחקות במסד ממילא). המלאי נבדק על סך הכמות של אותה וריאציה
    /// בכל השורות, כי אותו כיסא יכול להופיע פעמיים עם תוספות שונות. קופון (D41): חל רק על שורות שלא במבצע, ובקופון של
    /// קטגוריה רק על מוצרים ממנה; המינימום נבדק מול סכום כל השורות; ההובלה לא מוזלת.
    /// </summary>
    public static CartDto Price(IReadOnlyList<CartItemRow> items, IReadOnlyDictionary<int, CartVariantRow> variants,
        IReadOnlySet<int> visibleCategoryIds, CartCoupon? coupon = null)
    {
        var quantityByVariant = items.GroupBy(i => i.VariantId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var lines = items
            .Where(i => variants.ContainsKey(i.VariantId))
            .Select(i => PriceLine(i, variants[i.VariantId], quantityByVariant[i.VariantId], visibleCategoryIds))
            .ToList();

        var valid = lines.Where(l => l.Issue is null).ToList();
        var subtotal = valid.Sum(l => l.LineTotal);
        var delivery = valid.Sum(l => l.DeliveryFee);
        var couponDto = coupon is null ? null : PriceCoupon(coupon, valid, variants, subtotal);
        var discount = couponDto?.Discount ?? 0;

        return new CartDto(
            lines,
            lines.Sum(l => l.Quantity),
            subtotal,
            valid.Sum(l => l.LineSavings),
            delivery,
            subtotal - discount + delivery,
            CanCheckout: lines.Count > 0 && valid.Count == lines.Count && couponDto?.Issue is null,
            discount,
            couponDto);
    }

    /// <summary>
    /// הקופון מול השורות התקינות: קודם התוקף שלו, אחר כך המינימום, ואז הסכום שהוא חל עליו (שורות בלי מבצע, ובקטגוריה).
    /// </summary>
    private static CartCouponDto PriceCoupon(CartCoupon coupon, IReadOnlyList<CartLineDto> valid,
        IReadOnlyDictionary<int, CartVariantRow> variants, decimal subtotal)
    {
        var row = coupon.Row;
        var eligible = valid
            .Where(l => l.LineSavings == 0)
            .Where(l => coupon.CategoryScope is not { } scope || variants[l.VariantId].CategoryIds.Any(scope.Contains))
            .Sum(l => l.LineTotal);

        var issue = CouponRules.Availability(row, coupon.NowUtc)
                    ?? (row.MinOrderAmount is { } min && subtotal < min ? CouponRules.MinOrderNotMet : null)
                    ?? (eligible == 0 ? CouponRules.NotApplicable : null);
        return issue is null
            ? new CartCouponDto(row.Code, CouponRules.Discount(row, eligible), null, null)
            : new CartCouponDto(row.Code, 0, issue, CouponRules.Message(issue, row));
    }

    /// <summary>שורה אחת: הבחירות לתצוגה, המחירים, ההובלה, והבעיה הראשונה שנמצאה (אם יש).</summary>
    private static CartLineDto PriceLine(CartItemRow item, CartVariantRow variant, int variantQuantity,
        IReadOnlySet<int> visibleCategoryIds)
    {
        var options = variant.PriceOptions.Where(o => item.PriceOptionIds.Contains(o.OptionId)).ToList();
        var addons = variant.Addons.Where(a => item.AddonIds.Contains(a.Id)).ToList();
        var extras = options.Sum(o => o.PriceDelta) + addons.Sum(a => a.PriceDelta);

        var unit = ProductVariant.EffectivePriceOf(variant.Price, variant.SalePrice) + extras;
        var regularUnit = variant.Price + extras;

        var issue = !IsSellable(variant, visibleCategoryIds) ? ProductUnavailable
            : !variant.IsPurchasable ? OutOfStock
            : variant.Stock is { } stock && variantQuantity > stock ? QuantityUnavailable
            : FindSelectionError(variant, item.AddonIds, item.PriceOptionIds) is not null ? OptionUnavailable
            : null;

        var choices = variant.VariantValues
            .Select(v => new CartChoiceDto(v.Name, v.Value, 0))
            .Concat(options.Select(o => new CartChoiceDto(o.AttributeName, o.Label, o.PriceDelta)))
            .ToList();

        return new CartLineDto(
            item.Id,
            variant.ProductId,
            variant.ProductName,
            variant.Slug,
            variant.ImageUrl,
            variant.VariantId,
            variant.Sku,
            choices,
            addons.Select(a => new CartAddonDto(a.Id, a.Name, a.PriceDelta)).ToList(),
            item.Quantity,
            unit,
            regularUnit,
            unit * item.Quantity,
            (regularUnit - unit) * item.Quantity,
            variant.DeliveryFee * item.Quantity,
            issue,
            issue is null ? null : IssueMessages[issue]);
    }
}
