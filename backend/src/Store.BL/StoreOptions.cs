namespace Store.BL;

/// <summary>הגדרות החנות מהסעיף "Store" ב-appsettings.</summary>
public sealed class StoreOptions
{
    public const string SectionName = "Store";

    /// <summary>שם החנות לכותרות המיילים ולאתר (D46, D77).</summary>
    public string Name { get; set; } = DefaultName;

    /// <summary>שם החנות כשההגדרות לא קובעות אחר.</summary>
    public const string DefaultName = "פיניש";

    /// <summary>הכתובת שמקבלת התראות של החנות (הזמנה חדשה, פניות).</summary>
    public string NotificationEmail { get; set; } = "";

    /// <summary>כתובת האתר הציבורית, לבניית קישורים במיילים (למשל איפוס סיסמה).</summary>
    public string PublicBaseUrl { get; set; } = "";

    /// <summary>המייל של המנהלת הראשונה. נוצרת בעלייה בלי סיסמה, והסיסמה נקבעת דרך "שכחתי סיסמה".</summary>
    public string InitialAdminEmail { get; set; } = "";

    /// <summary>
    /// חלונות השעות שאפשר לבחור בתיאום הובלה (F29), למשל "08:00-12:00". רשימה קבועה שבעלת החנות תגדיר; כל עוד היא ריקה,
    /// אי אפשר לסמן הזמנה כ"תואמה הובלה".
    /// </summary>
    public List<string> DeliveryWindows { get; set; } = [];

    /// <summary>האם ליצור תפקידים ומנהלת ראשונה בעליית השרת. כבוי בבדיקות שלא משתמשות במסד.</summary>
    public bool SeedIdentityOnStartup { get; set; } = true;
}
