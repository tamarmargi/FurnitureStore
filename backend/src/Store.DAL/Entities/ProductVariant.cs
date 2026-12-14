using System.Linq.Expressions;

namespace Store.DAL.Entities;

/// <summary>
/// וריאציה של מוצר, עם מק"ט, מחיר ומלאי משלה. למוצר בלי מאפייני וריאציה יש וריאציה אחת.
/// Stock = null פירושו ייצור לפי הזמנה, בלי מעקב מלאי.
/// </summary>
public class ProductVariant : ITimestamped
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Sku { get; set; } = "";
    public string NormalizedSku { get; set; } = "";
    public decimal Price { get; set; }
    public decimal? SalePrice { get; set; }
    public int? Stock { get; set; }
    /// <summary>false = "אזל מהמלאי", או שהמנהלת סימנה "לא זמינה". מוצגת באפור ואי אפשר לבחור בה (F07).</summary>
    public bool IsAvailable { get; set; } = true;
    /// <summary>זמן אספקה של הווריאציה, כשהוא שונה מזה של המוצר.</summary>
    public int? LeadTimeMinDays { get; set; }
    public int? LeadTimeMaxDays { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<VariantAttributeValue> AttributeValues { get; set; } = [];

    /// <summary>
    /// הכלל היחיד ל"וריאציה שאפשר לקנות" (D23): מסומנת זמינה, ויש לה מלאי או שהיא בייצור לפי הזמנה (Stock = null).
    /// כ-Expression, כדי שהשאילתות במסד (סינון, דוגמאות צבע) והחישוב בזיכרון (מחיר) ישתמשו באותו תנאי בדיוק.
    /// </summary>
    public static readonly Expression<Func<ProductVariant, bool>> Purchasable =
        v => v.IsAvailable && (v.Stock == null || v.Stock > 0);

    private static readonly Func<ProductVariant, bool> PurchasableCheck = Purchasable.Compile();

    /// <summary>האם אפשר להוסיף את הווריאציה לסל עכשיו, לפי Purchasable. לא נשמר במסד.</summary>
    public bool IsPurchasable => PurchasableCheck(this);

    /// <summary>במבצע רק כשמחיר המבצע נמוך מהמחיר הרגיל. מחיר מבצע שווה או גבוה יותר לא נחשב מבצע (F05).</summary>
    public static bool IsOnSaleAt(decimal price, decimal? salePrice) => salePrice < price;

    /// <summary>המחיר שהלקוח משלם: מחיר המבצע כשיש מבצע תקף, אחרת המחיר הרגיל (D16).</summary>
    public static decimal EffectivePriceOf(decimal price, decimal? salePrice) =>
        IsOnSaleAt(price, salePrice) ? salePrice!.Value : price;

    /// <summary>המחיר שהלקוח משלם על הווריאציה. לא נשמר במסד.</summary>
    public decimal EffectivePrice => EffectivePriceOf(Price, SalePrice);

    /// <summary>אותו כלל Purchasable, לנתונים שנקראו מהמסד בלי הישות עצמה (למשל שורת עמוד המוצר).</summary>
    public static bool CanPurchase(bool isAvailable, int? stock) =>
        PurchasableCheck(new ProductVariant { IsAvailable = isAvailable, Stock = stock });
}
