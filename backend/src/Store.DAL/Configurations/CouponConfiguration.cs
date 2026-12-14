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

        builder.HasOne(c => c.Category)
            .WithMany()
            .HasForeignKey(c => c.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(c => c.NormalizedCode).IsUnique();
    }
}
