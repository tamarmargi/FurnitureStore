namespace Store.DAL.Entities;

/// <summary>
/// סל קניות. לאורח מזוהה לפי AnonymousToken מהעוגייה, ולמחובר לפי UserId. הסלים מתאחדים בהתחברות.
/// הסל לא שומר מחירים: המחיר מחושב בשרת בכל קריאה (R4).
/// </summary>
public class Cart : ITimestamped
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public Guid? AnonymousToken { get; set; }
    public int? CouponId { get; set; }
    public Coupon? Coupon { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    /// <summary>מונע אובדן עדכון כששתי בקשות משנות את אותו סל במקביל (לחיצה כפולה, כמה לשוניות).</summary>
    public byte[] RowVersion { get; set; } = [];

    public List<CartItem> Items { get; set; } = [];
}
