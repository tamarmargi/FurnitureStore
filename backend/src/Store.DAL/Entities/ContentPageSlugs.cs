namespace Store.DAL.Entities;

/// <summary>
/// חמשת עמודי התוכן הקבועים (F24, F25, F28, D35): הכתובת והכותרת ההתחלתית. אי אפשר להוסיף או למחוק עמודים, רק לערוך.
/// </summary>
public static class ContentPageSlugs
{
    public const string About = "about";
    public const string Terms = "terms";
    public const string Privacy = "privacy";
    public const string ShippingReturns = "shipping-returns";
    public const string Accessibility = "accessibility";

    /// <summary>
    /// העמודים לפי סדר ההצגה בממשק הניהול. אלה ערכי Seed (HasData): אין לשנות Slug או כותרת כאן, כי ה-Migration הבא
    /// ידרוס את הכותרת שהמנהלת קבעה. שינוי נעשה ב-Migration ידני (UPDATE לפי הכותרת הישנה).
    /// </summary>
    public static readonly IReadOnlyList<(string Slug, string Title)> All =
    [
        (About, "אודות"),
        (Terms, "תקנון"),
        (Privacy, "מדיניות פרטיות"),
        (ShippingReturns, "משלוחים והחזרות"),
        (Accessibility, "הצהרת נגישות"),
    ];

    /// <summary>האם ה-Slug (באותיות קטנות) הוא אחד מחמשת העמודים.</summary>
    public static bool IsKnown(string slug) => All.Any(p => p.Slug == slug);
}
