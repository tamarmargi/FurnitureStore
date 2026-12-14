using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    /// <summary>מותג עם שם ייחודי.</summary>
    public void Configure(EntityTypeBuilder<Brand> builder)
    {
        builder.Property(b => b.Name).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(b => b.LogoUrl).HasMaxLength(FieldLengths.Url);
        builder.HasIndex(b => b.Name).IsUnique();
    }
}
