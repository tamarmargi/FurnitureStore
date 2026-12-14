using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    /// <summary>
    /// עסקאות תשלום: מזהה העסקה בנדרים פלוס ייחודי (Idempotency), ועסקאות לא נמחקות לעולם יחד עם הזמנה.
    /// האינדקס על AttentionReason משרת את רשימת "דורש טיפול" בלוח הבקרה.
    /// </summary>
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.Property(p => p.ProviderTransactionId).HasMaxLength(100).IsRequired();
        builder.Property(p => p.ApprovalNumber).HasMaxLength(50);
        builder.Property(p => p.ResolvedBy).HasMaxLength(FieldLengths.UserName);
        builder.Property(p => p.ResolutionNote).HasMaxLength(FieldLengths.ShortText);
        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.HasOne(p => p.Order)
            .WithMany(o => o.Payments)
            .HasForeignKey(p => p.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.ProviderTransactionId).IsUnique();
        builder.HasIndex(p => p.OrderId);
        builder.HasIndex(p => new { p.AttentionReason, p.ResolvedAt });
    }
}
