using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    /// <summary>
    /// וריאציה עם מק"ט ייחודי ו-RowVersion, כדי ששני עדכוני מלאי מתחרים לא ידרסו זה את זה. מק"ט ריק מותר בטיוטה (D39) ולא
    /// נכלל באינדקס הייחודי.
    /// </summary>
    public void Configure(EntityTypeBuilder<ProductVariant> builder)
    {
        builder.Property(v => v.Sku).HasMaxLength(FieldLengths.Sku).IsRequired();
        builder.Property(v => v.NormalizedSku).HasMaxLength(FieldLengths.Sku).IsRequired();
        builder.Property(v => v.RowVersion).IsRowVersion();

        // הגנה אחרונה במסד: מלאי לא יורד מתחת לאפס ומחיר לא שלילי, גם אם יש באג בקוד.
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_ProductVariants_Stock", "Stock IS NULL OR Stock >= 0");
            t.HasCheckConstraint("CK_ProductVariants_Price", "Price >= 0");
        });

        builder.HasOne(v => v.Product)
            .WithMany(p => p.Variants)
            .HasForeignKey(v => v.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(v => v.NormalizedSku).IsUnique().HasFilter("[NormalizedSku] <> N''");
        builder.HasIndex(v => v.ProductId);
    }
}
