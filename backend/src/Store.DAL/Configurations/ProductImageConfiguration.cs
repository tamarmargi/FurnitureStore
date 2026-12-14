using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    /// <summary>תמונות מוצר, לפי סדר הצגה. נמחקות יחד עם המוצר.</summary>
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.Property(i => i.Url).HasMaxLength(FieldLengths.Url).IsRequired();
        builder.Property(i => i.Alt).HasMaxLength(FieldLengths.Name);

        builder.HasOne(i => i.Product)
            .WithMany(p => p.Images)
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.Option)
            .WithMany()
            .HasForeignKey(i => i.OptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(i => new { i.ProductId, i.SortOrder });
        builder.HasIndex(i => i.OptionId);
    }
}
