using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class ProductPriceOptionConfiguration : IEntityTypeConfiguration<ProductPriceOption>
{
    /// <summary>כל ערך מופיע פעם אחת לכל מוצר. נמחק יחד עם המוצר.</summary>
    public void Configure(EntityTypeBuilder<ProductPriceOption> builder)
    {
        builder.HasOne(o => o.Product)
            .WithMany(p => p.PriceOptions)
            .HasForeignKey(o => o.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(o => o.Attribute)
            .WithMany()
            .HasForeignKey(o => o.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(o => o.Option)
            .WithMany()
            .HasForeignKey(o => o.OptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => new { o.ProductId, o.AttributeId, o.OptionId }).IsUnique();
        builder.HasIndex(o => o.AttributeId);
        builder.HasIndex(o => o.OptionId);
    }
}
