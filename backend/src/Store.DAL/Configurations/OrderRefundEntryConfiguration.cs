using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class OrderRefundEntryConfiguration : IEntityTypeConfiguration<OrderRefundEntry>
{
    /// <summary>יומן ההחזרים: נמחק עם ההזמנה, ואינדקס לפי התאריך לסכום ההחזרים של החודש בלוח הבקרה.</summary>
    public void Configure(EntityTypeBuilder<OrderRefundEntry> builder)
    {
        builder.Property(r => r.RecordedBy).HasMaxLength(FieldLengths.UserName).IsRequired();

        builder.HasOne(r => r.Order)
            .WithMany(o => o.Refunds)
            .HasForeignKey(r => r.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(r => new { r.RecordedAt, r.Amount });
        builder.HasIndex(r => r.OrderId);
    }
}
