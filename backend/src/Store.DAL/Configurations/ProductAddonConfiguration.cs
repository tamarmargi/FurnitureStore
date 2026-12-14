using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class ProductAddonConfiguration : IEntityTypeConfiguration<ProductAddon>
{
    /// <summary>תוספות של מוצר. נמחקות יחד עם המוצר.</summary>
    public void Configure(EntityTypeBuilder<ProductAddon> builder)
    {
        builder.Property(a => a.Name).HasMaxLength(FieldLengths.Name).IsRequired();

        builder.HasOne(a => a.Product)
            .WithMany(p => p.Addons)
            .HasForeignKey(a => a.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
