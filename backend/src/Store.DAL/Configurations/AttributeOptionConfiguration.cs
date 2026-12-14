using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class AttributeOptionConfiguration : IEntityTypeConfiguration<AttributeOption>
{
    /// <summary>ערך ייחודי בתוך המאפיין שלו. נמחק יחד עם המאפיין.</summary>
    public void Configure(EntityTypeBuilder<AttributeOption> builder)
    {
        builder.Property(o => o.Label).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(o => o.HexColor).HasMaxLength(9);
        builder.Property(o => o.SwatchUrl).HasMaxLength(FieldLengths.Url);

        builder.HasOne(o => o.Attribute)
            .WithMany(a => a.Options)
            .HasForeignKey(o => o.AttributeId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.AttributeId, o.Label }).IsUnique();
    }
}
