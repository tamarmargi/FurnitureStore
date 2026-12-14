namespace Store.DAL.Entities;

/// <summary>
/// קופון הנחה (F32): אחוז או סכום, עם מינימום הזמנה, הגבלה לקטגוריה, תוקף ומכסת שימוש.
/// UsedCount מוגן ב-RowVersion, כדי ששני לקוחות לא ינצלו יחד את השימוש האחרון.
/// </summary>
public class Coupon : ITimestamped
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string NormalizedCode { get; set; } = "";
    public CouponType Type { get; set; }
    public decimal Value { get; set; }
    public decimal? MinOrderAmount { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public int? UsageLimit { get; set; }
    public int UsedCount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
