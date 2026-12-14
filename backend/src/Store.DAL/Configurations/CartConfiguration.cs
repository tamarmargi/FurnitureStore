using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    /// <summary>סל אחד לכל משתמש ולכל טוקן אורח. האינדקסים הייחודיים חלים רק על ערכים שאינם null.</summary>
    public void Configure(EntityTypeBuilder<Cart> builder)
    {
        builder.HasOne(c => c.User)
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(c => c.Coupon)
            .WithMany()
            .HasForeignKey(c => c.CouponId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(c => c.UserId).IsUnique();
        builder.HasIndex(c => c.AnonymousToken).IsUnique();
        builder.HasIndex(c => c.UpdatedAt);
    }
}
