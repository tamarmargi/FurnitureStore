using Store.DAL.Entities;

namespace Store.DAL.Seeding;

/// <summary>הגדרת מאפיין לנתוני הבדיקה: קוד, שם, סוג, וערכים (עם צבע לעיגול כשיש).</summary>
public sealed record AttributeSpec(string Code, string Name, AttributeDataType DataType, string? Unit, (string Label, string? Hex)[] Options);

/// <summary>שיוך מאפיין לקטגוריה ראשית: איך הוא מתנהג בה.</summary>
public sealed record AttributeBinding(string Code, AttributeUsage Usage, bool IsFilter, bool IsRequired = false);

/// <summary>
/// הגדרת קטגוריה: שם, Slug, ולקטגוריה שיש בה מוצרים גם המילה שפותחת את שם המוצר, טווח מחירים וקידומת מק"ט.
/// המאפיינים מוגדרים בקטגוריה הראשית, ותתי-הקטגוריות יורשות אותם.
/// </summary>
public sealed record CategorySpec(
    string Name,
    string Slug,
    string? ProductWord = null,
    int MinPrice = 0,
    int MaxPrice = 0,
    string SkuPrefix = "",
    AttributeBinding[]? Attributes = null,
    CategorySpec[]? Children = null);

/// <summary>
/// הנתונים הקבועים לנתוני הבדיקה: עץ הקטגוריות לפי מפת האתר באיפיון, מותגים, מאפיינים, ושמות, ערים ורחובות לדוגמה.
/// אין כאן נתונים אמיתיים של לקוחות: המיילים הם ב-example.com והטלפונים אקראיים.
/// </summary>
public static class SeedData
{
    public static readonly string[] Brands = ["יוניברסל", "מגה פולימרים", "PERFECT", "ת.ב.י", "ייצור עצמי"];

    public static readonly AttributeSpec[] Attributes =
    [
        new("color", "צבע", AttributeDataType.Option, null,
        [
            ("אפור בהיר", "#C9C6BF"), ("אפור כהה", "#4A4A4A"), ("בז'", "#D8C7A8"), ("לבן", "#F5F5F2"),
            ("שחור", "#1E1E1E"), ("אגוז", "#6B4A2E"), ("אלון", "#B8925E"), ("ירוק בקבוק", "#1F4D3A"), ("כחול נייבי", "#1F2A44"),
        ]),
        new("mattress_size", "מידת מזרן", AttributeDataType.Option, null,
            [("80/190", null), ("90/190", null), ("120/190", null), ("140/190", null), ("160/200", null)]),
        new("material", "חומר", AttributeDataType.MultiOption, null,
            [("עץ מלא", null), ("סנדוויץ'", null), ("פורמייקה", null), ("ריפוד בד", null), ("מתכת", null), ("דמוי עור", null)]),
        new("firmness", "רמת קושי", AttributeDataType.Number, null, []),
        new("mattress_type", "סוג מזרן", AttributeDataType.Option, null,
            [("קפיצי פוקט", null), ("ספוג", null), ("ויסקו", null), ("לטקס", null)]),
        new("sofa_bed", "נפתחת למיטה", AttributeDataType.Boolean, null, []),
        new("storage_box", "ארגז מצעים", AttributeDataType.Boolean, null, []),
        new("seats", "מספר מושבים", AttributeDataType.Number, null, []),
        new("doors_count", "מספר דלתות", AttributeDataType.Number, null, []),
        new("handles", "ידיות", AttributeDataType.Option, null, [("ידית כסף", null), ("ידית זהב", null), ("ידית שחורה", null)]),
    ];

    private static readonly AttributeBinding Color = new("color", AttributeUsage.Variant, IsFilter: true, IsRequired: true);
    private static readonly AttributeBinding Size = new("mattress_size", AttributeUsage.Variant, IsFilter: true, IsRequired: true);
    private static readonly AttributeBinding Material = new("material", AttributeUsage.Info, IsFilter: true);
    private static readonly AttributeBinding Handles = new("handles", AttributeUsage.PriceOption, IsFilter: false);

    public static readonly CategorySpec[] Categories =
    [
        new("סלון ומערכות ישיבה", "living-room",
            Attributes: [Color, Material, new("sofa_bed", AttributeUsage.Info, true), new("storage_box", AttributeUsage.Info, true),
                new("seats", AttributeUsage.Info, true)],
            Children:
            [
                new("ספות מעוצבות", "designer-sofas", "ספה", 2900, 12900, "LS"),
                new("ספות ריקליינר", "recliner-sofas", "ספת ריקליינר", 4900, 15900, "LR"),
                new("כורסאות", "armchairs", "כורסה", 990, 4900, "LA"),
            ]),
        new("פינת אוכל", "dining",
            Attributes: [Color, Material],
            Children:
            [
                new("שולחנות", "tables", "שולחן אוכל", 1490, 7900, "DT"),
                new("כסאות", "chairs", "כיסא", 249, 1290, "DC"),
            ]),
        new("חדר שינה", "bedroom",
            Attributes: [Color, Size, Material, new("storage_box", AttributeUsage.Info, true)],
            Children:
            [
                new("חדרי שינה קומפלט", "complete-bedrooms", "חדר שינה", 6900, 24900, "BC"),
                new("מיטות בהפרדה", "separate-beds", "מיטות בהפרדה", 2900, 8900, "BS"),
                new("מיטות מרופדות", "upholstered-beds", "מיטה מרופדת", 1990, 6900, "BU"),
            ]),
        new("חדרי ילדים ונוער", "kids",
            Attributes: [Color, Size, Material],
            Children:
            [
                new("מיטות הייריזר", "trundle-beds", "מיטת הייריזר", 1490, 5900, "KT"),
                new("מיטות קומתיים", "bunk-beds", "מיטת קומתיים", 1990, 6900, "KB"),
                new("ספות נוער", "teen-sofas", "ספת נוער", 1290, 3900, "KS"),
            ]),
        new("חדר אירוח", "guest-room", "ספת אירוח", 2490, 7900, "GR",
            Attributes: [Color, Material, new("sofa_bed", AttributeUsage.Info, true)]),
        new("ארונות ואחסון", "closets", "ארון", 2490, 14900, "CL",
            Attributes: [Color, Material, new("doors_count", AttributeUsage.Info, true), Handles]),
        new("ספריות קודש", "holy-books", "ספריית קודש", 1900, 12900, "HB",
            Attributes: [Color, Material, Handles]),
        new("משרד ביתי", "home-office", "שולחן כתיבה", 490, 4500, "OF",
            Attributes: [Color, Material]),
        new("מזרנים", "mattresses", "מזרן", 690, 5900, "MT",
            Attributes: [Size, new("firmness", AttributeUsage.Info, true), new("mattress_type", AttributeUsage.Info, true)]),
        new("רהיטים משלימים", "accessories", "שידה", 190, 2490, "AC",
            Attributes: [Color, Material]),
    ];

    public static readonly string[] Models =
    [
        "ונציה", "פריז", "מילאנו", "רומא", "לונדון", "אמסטרדם", "דבלין", "שינה חלומית", "רבלס", "מקסי", "נורדי", "טוסקנה",
        "ברצלונה", "אורלנדו", "מונקו", "אתונה", "ליסבון", "פראג", "וינה", "ברלין", "אוסלו", "הלסינקי", "ג'נבה", "ציריך",
        "סביליה", "מדריד", "פירנצה", "נאפולי", "ניס", "בורדו", "ליון", "קורפו", "לורן", "TLV", "FLEX", "קלאסיק", "מודרן", "הרמוניה",
    ];

    public static readonly string[] FirstNames =
    [
        "יוסף", "משה", "אברהם", "דוד", "יעקב", "שמואל", "אליהו", "חיים", "מרדכי", "אהרון",
        "שרה", "רבקה", "רחל", "לאה", "מרים", "אסתר", "חנה", "יהודית", "דבורה", "נחמה",
    ];

    public static readonly string[] LastNames =
    [
        "כהן", "לוי", "מזרחי", "פרץ", "ביטון", "אברהם", "פרידמן", "גולדברג", "שפירא", "רוזנברג",
        "קליין", "וייס", "אזולאי", "דהן", "אוחיון", "ברגר", "הורוביץ", "לנדאו", "שטרן", "גרינברג",
    ];

    public static readonly string[] Cities =
    [
        "בני ברק", "ירושלים", "בית שמש", "ביתר עילית", "אלעד", "מודיעין עילית", "פתח תקווה", "אשדוד",
        "חיפה", "רחובות", "נתניה", "צפת", "טבריה", "קריית גת", "אופקים", "רכסים",
    ];

    public static readonly string[] Streets =
    [
        "רבי עקיבא", "ז'בוטינסקי", "הרצל", "ירושלים", "הרב קוק", "חזון איש", "הנביאים", "יפו",
        "המעיין", "הגפן", "התאנה", "הזית", "אבן גבירול", "בן גוריון", "ויצמן", "הרימון",
    ];

    public static readonly string[] DeliveryWindows = ["08:00–12:00", "12:00–16:00", "16:00–20:00"];

    public static readonly string[] DeliveryNotes =
        ["להתקשר חצי שעה לפני", "כניסה מהחצר האחורית", "הדלת השנייה משמאל", "אין חניה ברחוב, לחנות בחניון"];

    public static readonly string[] QuestionMessages =
    [
        "האם הדגם מגיע גם בצבע אחר?", "מה זמן האספקה למידה 140/190?", "האם אפשר לראות את הדגם באולם התצוגה?",
        "האם ההרכבה כלולה במחיר?", "מה רוחב הדגם בפועל?", "האם יש אחריות על הריפוד?",
    ];

    public static readonly string[] QuoteMessages =
    [
        "צריך ארון במידה 2.70 על 2.40", "מעוניינים בספרייה לכל אורך הקיר, 3.20 מטר", "מיטה במידה מיוחדת 100/200",
        "שולחן אוכל ל-14 סועדים", "ספה פינתית במידות 3.10 על 2.20",
    ];

    public static readonly string[] ContactMessages =
    [
        "מה שעות הפתיחה בערב חג?", "רציתי לברר לגבי הזמנה קיימת", "האם יש חניה ליד אולם התצוגה?", "אפשר לקבל קטלוג?",
    ];
}
