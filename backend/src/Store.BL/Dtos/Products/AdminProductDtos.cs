using Store.BL.Dtos.Common;

namespace Store.BL.Dtos.Products;

/// <summary>
/// פרמטרי רשימת המוצרים בניהול (F26, R9), מה-Query String:
/// <c>?q=ספה&amp;categoryId=12&amp;status=Published&amp;stock=outOfStock&amp;sort=price&amp;dir=asc&amp;page=1</c>.
/// </summary>
public sealed class AdminProductQueryParameters : PagedQuery
{
    public const int MaxPageSize = 100;
    public const int DefaultAdminPageSize = 25;

    /// <summary>ברירת מחדל של 25 מוצרים בעמוד.</summary>
    public AdminProductQueryParameters() => PageSize = DefaultAdminPageSize;

    /// <summary>חיפוש לפי שם (מילים) או תחילת מק"ט.</summary>
    public string? Q { get; set; }

    /// <summary>קטגוריה, כולל תתי-הקטגוריות שלה.</summary>
    public int? CategoryId { get; set; }

    /// <summary>סטטוסים (Draft, Published, Hidden), כפרמטר חוזר. בלי ערך: הכול.</summary>
    public List<string> Status { get; set; } = [];

    /// <summary>inStock או outOfStock. בלי ערך: הכול.</summary>
    public string? Stock { get; set; }

    /// <summary>updatedAt (ברירת מחדל), createdAt, name, sku, price.</summary>
    public string? Sort { get; set; }

    /// <summary>asc או desc. בלי ערך: שם ומק"ט עולה, השאר יורד.</summary>
    public string? Dir { get; set; }
}

/// <summary>
/// שורה ברשימת המוצרים בניהול. SaleType = Purchase או Quote (מחיר לפי הצעה, בלי מחירים). TrackedStock = סכום המלאי של
/// הווריאציות עם מעקב (null כשאין); HasMadeToOrder = יש וריאציה בייצור לפי הזמנה. RowVersion ב-Base64, לפעולות Bulk.
/// </summary>
public sealed record AdminProductListItemDto(
    int Id,
    string Name,
    string Sku,
    string Slug,
    string? MainImageUrl,
    int PrimaryCategoryId,
    string PrimaryCategoryName,
    string SaleType,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? EffectiveMinPrice,
    bool IsOnSale,
    bool IsInStock,
    int? TrackedStock,
    bool HasMadeToOrder,
    string Status,
    DateTime UpdatedAt,
    string? UpdatedBy,
    string RowVersion);

/// <summary>
/// פעולה על עד 100 מוצרים (R8, D38). Action אחד מ-<see cref="BulkProductActions"/>. Percent: לשינוי מחיר (‎-90 עד 500,
/// לא 0) ולמבצע (אחוז הנחה 1 עד 95). CategoryId: להוספה, הסרה והעברה של קטגוריה.
/// </summary>
public sealed record BulkProductActionRequest(
    string? Action,
    IReadOnlyList<BulkProductItem>? Items,
    decimal? Percent,
    int? CategoryId);

/// <summary>מוצר אחד בבקשת Bulk, עם ה-RowVersion שהמנהלת ראתה ברשימה.</summary>
public sealed record BulkProductItem(int Id, string RowVersion);

/// <summary>הפעולות שאפשר להריץ על כמה מוצרים יחד (D38).</summary>
public static class BulkProductActions
{
    /// <summary>העלאה או הורדה של כל המחירים באחוזים, כולל מחיר המבצע ואפשרויות המחיר (ידיות, רגליים).</summary>
    public const string ChangePrice = "changePrice";

    /// <summary>מבצע: אחוז הנחה מהמחיר של כל וריאציה.</summary>
    public const string SetSale = "setSale";

    /// <summary>ביטול המבצע בכל הווריאציות.</summary>
    public const string RemoveSale = "removeSale";

    /// <summary>הוספה לקטגוריה, בלי להסיר מהקטגוריות הקיימות.</summary>
    public const string AddCategory = "addCategory";

    /// <summary>הסרה מקטגוריה. מוצר תמיד נשאר עם קטגוריה אחת לפחות.</summary>
    public const string RemoveCategory = "removeCategory";

    /// <summary>העברה: הקטגוריה החדשה מחליפה את כל הקטגוריות והופכת לראשית.</summary>
    public const string MoveCategory = "moveCategory";

    /// <summary>הסתרה ממוצג. טיוטה לא משתנה.</summary>
    public const string Hide = "hide";

    /// <summary>הצגה של מוצר מוסתר. טיוטה מתפרסמת רק מטופס העריכה, שבודק שדות חובה.</summary>
    public const string Show = "show";

    /// <summary>מחיקה קבועה. ההזמנות שומרות את השם והמחיר, והכתובת מפנה לקטגוריה הראשית.</summary>
    public const string Delete = "delete";

    public static readonly string[] All =
        [ChangePrice, SetSale, RemoveSale, AddCategory, RemoveCategory, MoveCategory, Hide, Show, Delete];
}
