using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class VariantAttributeValueConfiguration : IEntityTypeConfiguration<VariantAttributeValue>
{
    /// <summary>ערך אחד לכל מאפיין בווריאציה. האינדקס על (AttributeId, OptionId) משמש לסינון ול-Facets של צבע ומידה.</summary>
    public void Configure(EntityTypeBuilder<VariantAttributeValue> builder)
    {
        builder.HasKey(v => new { v.VariantId, v.AttributeId });

        builder.HasOne(v => v.Variant)
            .WithMany(x => x.AttributeValues)
            .HasForeignKey(v => v.VariantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(v => v.Attribute)
            .WithMany()
            .HasForeignKey(v => v.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.Option)
            .WithMany()
            .HasForeignKey(v => v.OptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(v => new { v.AttributeId, v.OptionId, v.VariantId });
        builder.HasIndex(v => v.OptionId);
    }
}
