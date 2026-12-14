using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class LeadStatusHistoryConfiguration : IEntityTypeConfiguration<LeadStatusHistory>
{
    /// <summary>היסטוריית סטטוסים של פנייה, לפי סדר הזמן.</summary>
    public void Configure(EntityTypeBuilder<LeadStatusHistory> builder)
    {
        builder.Property(h => h.ChangedBy).HasMaxLength(FieldLengths.UserName).IsRequired();

        builder.HasOne(h => h.Lead)
            .WithMany(l => l.StatusHistory)
            .HasForeignKey(h => h.LeadId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(h => new { h.LeadId, h.ChangedAt });
    }
}
