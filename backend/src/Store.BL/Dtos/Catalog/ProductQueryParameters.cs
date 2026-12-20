using Store.BL.Dtos.Common;

namespace Store.BL.Dtos.Catalog;

/// <summary>
/// פרמטרי רשימת המוצרים באתר (R1), מה-Query String:
/// <c>?category=bedroom/separate-beds&amp;priceMin=1000&amp;priceMax=6000&amp;attr=color:12,mattress_size:3&amp;inStock=true&amp;sort=price&amp;dir=asc&amp;page=2</c>.
/// </summary>
public sealed class ProductQueryParameters : PagedQuery
{
    public const int MaxPageSize = 48;

    /// <summary>נתיב הקטגוריה מעץ הקטגוריות (Path), למשל "bedroom" או "bedroom/separate-beds". כולל תתי-קטגוריות.</summary>
    public string? Category { get; set; }

    /// <summary>טקסט חיפוש (R2): שם דגם, מק"ט או שורת תיאור. משתלב עם כל שאר הסינונים והמיון.</summary>
    public string? Q { get; set; }

    public decimal? PriceMin { get; set; }
    public decimal? PriceMax { get; set; }

    /// <summary>
    /// מסנני מאפיינים בצורה "קוד:ערך", מופרדים בפסיק או כפרמטר חוזר: color:12 (ערך מרשימה), sofa_bed:true (כן/לא),
    /// firmness:3-6 (טווח מספרי).
    /// </summary>
    public List<string> Attr { get; set; } = [];

    /// <summary>מזהי מותגים, כפרמטר חוזר: brand=1&amp;brand=2. מספיק שהמוצר מאחד מהם.</summary>
    public List<int> Brand { get; set; } = [];

    /// <summary>רק מוצרים שאפשר לקנות עכשיו.</summary>
    public bool InStock { get; set; }

    /// <summary>רק מוצרים במבצע (F05).</summary>
    public bool OnSale { get; set; }

    /// <summary>recommended (ברירת מחדל), bestSelling, price, newest, relevance (ברירת המחדל כשיש q).</summary>
    public string? Sort { get; set; }

    /// <summary>asc או desc. בלי ערך: מחיר עולה, והשאר יורד.</summary>
    public string? Dir { get; set; }

    /// <summary>כל מסנני המאפיינים כרשימה אחת, אחרי פיצול הפסיקים. ערך ריק (?attr=) מגיע כ-null ומדולג.</summary>
    public IEnumerable<string> AttrTokens =>
        Attr.Where(a => !string.IsNullOrWhiteSpace(a))
            .SelectMany(a => a.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
