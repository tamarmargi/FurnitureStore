using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    /// <summary>משתמשים בטבלה Users. NormalizedEmail ייחודי, כדי שלא ייפתחו שני חשבונות לאותו מייל.</summary>
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.ToTable("Users");
        builder.Property(u => u.FullName).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(u => u.PhoneNumber).HasMaxLength(FieldLengths.Phone);
        builder.Property(u => u.PendingEmail).HasMaxLength(FieldLengths.Email);
        builder.HasIndex(u => u.NormalizedEmail).IsUnique();

        builder.HasOne(u => u.Address)
            .WithOne(a => a.User)
            .HasForeignKey<UserAddress>(a => a.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
