using Store.DAL.Entities;

namespace Store.DAL.Repositories;

/// <summary>שורה בסל כפי שנשמרה: וריאציה, כמות והבחירות. בלי מחירים, כי הסל לא שומר מחיר (R4).</summary>
public sealed record CartItemRow(int Id, int VariantId, int Quantity, IReadOnlyList<int> AddonIds, IReadOnlyList<int> PriceOptionIds);

/// <summary>
/// כל מה שצריך כדי לבדוק ולתמחר וריאציה בסל: המחיר והמלאי שלה, המוצר (סטטוס, קטגוריות, הובלה), התמונה,
/// ערכי הווריאציה לתצוגה, והתוספות ואפשרויות המחיר של המוצר.
/// </summary>
public sealed record CartVariantRow
{
    public required int VariantId { get; init; }
    public required string Sku { get; init; }
    public required decimal Price { get; init; }
    public decimal? SalePrice { get; init; }
    public int? Stock { get; init; }
    public required bool IsAvailable { get; init; }
    public required int ProductId { get; init; }
    public required string ProductName { get; init; }
    public required string Slug { get; init; }
    public required ProductStatus Status { get; init; }
    public required SaleType SaleType { get; init; }
    public required decimal DeliveryFee { get; init; }
    public required IReadOnlyList<int> CategoryIds { get; init; }

    /// <summary>תמונה בצבע של הווריאציה אם יש, אחרת התמונה הראשית.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>ערכי מאפייני הווריאציה לתצוגה בסל, למשל "צבע: אפור".</summary>
    public required IReadOnlyList<CartChoiceRow> VariantValues { get; init; }

    /// <summary>כל התוספות של המוצר, גם לא פעילות, כדי לסמן שורה שתוספת שלה הוסרה.</summary>
    public required IReadOnlyList<CartAddonRow> Addons { get; init; }

    /// <summary>כל אפשרויות המחיר של המוצר (D17), גם לא זמינות.</summary>
    public required IReadOnlyList<CartPriceOptionRow> PriceOptions { get; init; }

    /// <summary>אפשר לקנות את הווריאציה עכשיו (D23), לפי הכלל של ProductVariant.</summary>
    public bool IsPurchasable => ProductVariant.CanPurchase(IsAvailable, Stock);
}

/// <summary>מאפיין וערך לתצוגה: "צבע" / "אפור".</summary>
public sealed record CartChoiceRow(string Name, string Value);

/// <summary>תוספת של המוצר.</summary>
public sealed record CartAddonRow(int Id, string Name, decimal PriceDelta, bool IsActive);

/// <summary>ערך באפשרות מחיר של המוצר. OptionId הוא מה שנשמר בשורת הסל.</summary>
public sealed record CartPriceOptionRow(int AttributeId, string AttributeName, int OptionId, string Label, decimal PriceDelta,
    bool IsAvailable);
