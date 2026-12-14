using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class CatalogAttributeConfiguration : IEntityTypeConfiguration<CatalogAttribute>
{
    /// <summary>ספריית המאפיינים נשמרת בטבלה Attributes, עם Code ייחודי.</summary>
    public void Configure(EntityTypeBuilder<CatalogAttribute> builder)
    {
        builder.ToTable("Attributes");
        builder.Property(a => a.Code).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Name).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(a => a.Unit).HasMaxLength(20);
        builder.Property(a => a.RowVersion).IsRowVersion();
        builder.HasIndex(a => a.Code).IsUnique();
    }
}
