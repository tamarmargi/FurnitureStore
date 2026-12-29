using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>
    /// הזמנה: מספר רץ מ-Sequence, טוקן ציבורי ייחודי, RowVersion לעדכון סטטוס,
    /// מזהה העסקה בנדרים פלוס (ייחודי), ואינדקסים לרשימת ההזמנות בניהול (סטטוס ותאריך, טלפון, שם) וללוח הבקרה (תאריך התשלום).
    /// </summary>
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.Property(o => o.OrderNumber).UseSequence(AppDbContext.OrderNumberSequence);
        builder.Property(o => o.FirstName).HasMaxLength(100).IsRequired();
        builder.Property(o => o.LastName).HasMaxLength(100).IsRequired();
        builder.Property(o => o.Phone).HasMaxLength(FieldLengths.Phone).IsRequired();
        builder.Property(o => o.Email).HasMaxLength(FieldLengths.Email).IsRequired();
        builder.Property(o => o.City).HasMaxLength(FieldLengths.City).IsRequired();
        builder.Property(o => o.Street).HasMaxLength(FieldLengths.Street).IsRequired();
        builder.Property(o => o.Floor).HasMaxLength(FieldLengths.Floor);
        builder.Property(o => o.DeliveryNotes).HasMaxLength(FieldLengths.ShortText);
        builder.Property(o => o.CouponCode).HasMaxLength(50);
        builder.Property(o => o.DeliveryWindow).HasMaxLength(50);
        builder.Property(o => o.InternalNotes).HasMaxLength(4000);
        builder.Property(o => o.PaymentTransactionId).HasMaxLength(50);
        builder.Property(o => o.PaymentKey).HasMaxLength(50);
        builder.Property(o => o.RowVersion).IsRowVersion();

        // עד 12 תשלומים בכל הזמנה (F17).
        builder.ToTable(t => t.HasCheckConstraint("CK_Orders_Installments", "Installments BETWEEN 1 AND 12"));

        builder.HasOne(o => o.User)
            .WithMany()
            .HasForeignKey(o => o.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(o => o.Coupon)
            .WithMany()
            .HasForeignKey(o => o.CouponId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => o.OrderNumber).IsUnique();
        builder.HasIndex(o => o.PublicToken).IsUnique();
        // ה-callback מזהה את ההזמנה לפי העסקה שנפתחה לה בנדרים פלוס (D82).
        builder.HasIndex(o => o.PaymentTransactionId).IsUnique();
        builder.HasIndex(o => new { o.Status, o.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(o => o.CreatedAt).IsDescending();
        // Total באינדקס, כדי שסכום החודש בלוח הבקרה ייקרא מהאינדקס בלי לגשת לכל הזמנה.
        builder.HasIndex(o => new { o.PaidAt, o.Total });
        builder.HasIndex(o => o.Phone);
        builder.HasIndex(o => o.LastName);
        builder.HasIndex(o => o.FirstName);
        builder.HasIndex(o => o.UserId);
        builder.HasIndex(o => o.CartId);
        builder.HasIndex(o => o.CouponId);
    }
}
