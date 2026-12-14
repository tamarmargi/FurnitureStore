using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class ProductAttributeValueConfiguration : IEntityTypeConfiguration<ProductAttributeValue>
{
    /// <summary>
    /// ערכי מאפיינים של מוצר, עם שני אינדקסים לסינון ול-Facets: לפי ערך מרשימה ולפי טווח מספרי.
    /// מאפיין או ערך שבשימוש לא נמחקים (Restrict), כדי לא לאבד נתוני מוצרים.
    /// </summary>
    public void Configure(EntityTypeBuilder<ProductAttributeValue> builder)
    {
        builder.Property(v => v.NumberValue).HasPrecision(12, 3);
        builder.Property(v => v.TextValue).HasMaxLength(FieldLengths.ShortText);

        builder.HasOne(v => v.Product)
            .WithMany(p => p.AttributeValues)
            .HasForeignKey(v => v.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(v => v.Attribute)
            .WithMany()
            .HasForeignKey(v => v.AttributeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(v => v.Option)
            .WithMany()
            .HasForeignKey(v => v.OptionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(v => new { v.AttributeId, v.OptionId, v.ProductId });
        builder.HasIndex(v => new { v.AttributeId, v.NumberValue, v.ProductId });
        // אותו ערך לא נשמר פעמיים במוצר. בלי Filter, NULL נחשב שווה: מאפיין שאינו מרשימה מקבל שורה אחת בלבד.
        builder.HasIndex(v => new { v.ProductId, v.AttributeId, v.OptionId }).IsUnique().HasFilter(null);
    }
}
