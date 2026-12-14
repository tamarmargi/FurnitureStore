using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    /// <summary>
    /// שורות הזמנה. הקישור למוצר ולווריאציה לא נמחק ב-Cascade: לפני מחיקת מוצר ה-Repository מאפס אותו,
    /// וה-Snapshot נשאר בהזמנה.
    /// </summary>
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.Property(i => i.NameSnapshot).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(i => i.SkuSnapshot).HasMaxLength(FieldLengths.Sku).IsRequired();
        builder.Property(i => i.OptionsSnapshot).IsRequired();
        builder.ToTable(t => t.HasCheckConstraint("CK_OrderItems_Quantity", "Quantity > 0"));

        builder.HasOne(i => i.Order)
            .WithMany(o => o.Items)
            .HasForeignKey(i => i.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(i => i.Product)
            .WithMany()
            .HasForeignKey(i => i.ProductId)
            .OnDelete(DeleteBehavior.ClientSetNull);

        builder.HasOne(i => i.Variant)
            .WithMany()
            .HasForeignKey(i => i.VariantId)
            .OnDelete(DeleteBehavior.ClientSetNull);

        builder.HasIndex(i => i.OrderId);
        builder.HasIndex(i => i.ProductId);
        builder.HasIndex(i => i.VariantId);
    }
}
