using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class UserAddressConfiguration : IEntityTypeConfiguration<UserAddress>
{
    /// <summary>כתובת אחת לכל משתמש: המפתח הוא UserId.</summary>
    public void Configure(EntityTypeBuilder<UserAddress> builder)
    {
        builder.HasKey(a => a.UserId);
        builder.Property(a => a.City).HasMaxLength(FieldLengths.City).IsRequired();
        builder.Property(a => a.Street).HasMaxLength(FieldLengths.Street).IsRequired();
        builder.Property(a => a.Floor).HasMaxLength(FieldLengths.Floor);
        builder.Property(a => a.Notes).HasMaxLength(FieldLengths.ShortText);
    }
}
