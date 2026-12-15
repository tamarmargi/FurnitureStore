namespace Store.BL.Dtos.Admin;

/// <summary>
/// לוח הבקרה בניהול (F29, D32). היום והחודש לפי שעון ישראל.
/// PaidToday = הזמנות שהתשלום שלהן אושר היום. MonthRevenue = כל מה ששולם החודש, פחות ההחזרים שנרשמו
/// החודש ביומן ההחזרים (תיקון החזר נספר בחודש שבו נעשה).
/// AwaitingScheduling = שולמה, בייצור או מוכנה להובלה. DeliveriesToday = תואמה הובלה להיום. NewLeads = פניות חדשות
/// בלי ספאם. PaymentsNeedingAttention = עסקאות שסומנו לטיפול ועוד לא טופלו. OutOfStockProducts = מוצרים מוצגים
/// לקנייה שאין להם מלאי. CalculatedAt = מתי חושב (ה-Cache שומר עד דקה).
/// </summary>
public sealed record DashboardStatsDto(
    int PaidToday,
    decimal MonthRevenue,
    int AwaitingScheduling,
    int DeliveriesToday,
    int NewLeads,
    int PaymentsNeedingAttention,
    int OutOfStockProducts,
    DateTime CalculatedAt);
