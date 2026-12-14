using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    /// <summary>היסטוריית סטטוסים, לפי סדר הזמן בכל הזמנה.</summary>
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.Property(h => h.ChangedBy).HasMaxLength(FieldLengths.UserName).IsRequired();
        builder.Property(h => h.Note).HasMaxLength(FieldLengths.ShortText);

        builder.HasOne(h => h.Order)
            .WithMany(o => o.StatusHistory)
            .HasForeignKey(h => h.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(h => new { h.OrderId, h.ChangedAt });
    }
}
