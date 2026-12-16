namespace Store.BL.Dtos.Cart;

/// <summary>
/// הוספת פריט לסל. PriceOptionIds הם מזהי הערכים מעמוד המוצר (PriceOptionDto.Id): ערך אחד לכל מאפיין עם תוספת מחיר.
/// AddonIds הם מזהי התוספות שסומנו.
/// </summary>
public sealed class AddCartItemRequest
{
    public int VariantId { get; set; }
    public int Quantity { get; set; } = 1;
    public List<int> AddonIds { get; set; } = [];
    public List<int> PriceOptionIds { get; set; } = [];
}

/// <summary>שינוי הכמות של שורה בסל.</summary>
public sealed class UpdateCartItemRequest
{
    public int Quantity { get; set; }
}

/// <summary>
/// הסל עם המחירים שחושבו בשרת עכשיו (R4). Subtotal = סכום השורות, Discount = הנחת הקופון, DeliveryTotal = הובלה של
/// כל המוצרים (F30), Total = Subtotal - Discount + DeliveryTotal, כולל מע"מ. שורה עם בעיה (Issue) לא נספרת בסכומים,
/// ו-CanCheckout=false עד שמטפלים בה; כך גם קופון שלא חל (Coupon.Issue), עד שמסירים אותו.
/// </summary>
public sealed record CartDto(
    IReadOnlyList<CartLineDto> Lines,
    int ItemCount,
    decimal Subtotal,
    decimal Savings,
    decimal DeliveryTotal,
    decimal Total,
    bool CanCheckout,
    decimal Discount = 0,
    CartCouponDto? Coupon = null);

/// <summary>
/// הקופון שבסל (F32, D41): הקוד, ההנחה, וכשהוא לא חל עכשיו גם הסיבה (CouponInactive, CouponNotStarted, CouponExpired,
/// CouponExhausted, CouponMinOrderNotMet, CouponNotApplicable) והודעה ללקוח. אז Discount = 0.
/// </summary>
public sealed record CartCouponDto(string Code, decimal Discount, string? Issue, string? IssueMessage);

/// <summary>הזנת קוד קופון בסל.</summary>
public sealed record ApplyCouponRequest(string? Code);

/// <summary>
/// שורה בסל. UnitPrice = מחיר יחידה בפועל כולל אפשרויות ותוספות; RegularUnitPrice = אותו מחיר בלי מבצע.
/// Issue: ProductUnavailable, OutOfStock, QuantityUnavailable או OptionUnavailable, עם הודעה ללקוח ב-IssueMessage.
/// </summary>
public sealed record CartLineDto(
    int Id,
    int ProductId,
    string ProductName,
    string Slug,
    string? ImageUrl,
    int VariantId,
    string Sku,
    IReadOnlyList<CartChoiceDto> Choices,
    IReadOnlyList<CartAddonDto> Addons,
    int Quantity,
    decimal UnitPrice,
    decimal RegularUnitPrice,
    decimal LineTotal,
    decimal LineSavings,
    decimal DeliveryFee,
    string? Issue,
    string? IssueMessage);

/// <summary>בחירה בשורה: ערך וריאציה ("צבע: אפור") או אפשרות מחיר ("ידיות: זהב", עם התוספת).</summary>
public sealed record CartChoiceDto(string Name, string Value, decimal PriceDelta);

/// <summary>תוספת שנבחרה, עם המחיר שלה ליחידה.</summary>
public sealed record CartAddonDto(int Id, string Name, decimal PriceDelta);
