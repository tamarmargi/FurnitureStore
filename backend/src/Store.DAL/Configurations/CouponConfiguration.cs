using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class CouponConfiguration : IEntityTypeConfiguration<Coupon>
{
    /// <summary>קוד קופון ייחודי לפי הגרסה המנורמלת, בלי תלות באותיות גדולות וקטנות.</summary>
    public void Configure(EntityTypeBuilder<Coupon> builder)
    {
        builder.Property(c => c.Code).HasMaxLength(50).IsRequired();
        builder.Property(c => c.NormalizedCode).HasMaxLength(50).IsRequired();
        builder.Property(c => c.RowVersion).IsRowVersion();

        // Restrict ולא SetNull: מחיקת קטגוריה לא תהפוך בשקט קופון מוגבל לקופון על כל החנות.
        builder.HasOne(c => c.Category)
            .WithMany()
            .HasForeignKey(c => c.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.NormalizedCode).IsUnique();
    }
}
