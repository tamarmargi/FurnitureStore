using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class AdminChangeLogConfiguration : IEntityTypeConfiguration<AdminChangeLog>
{
    /// <summary>
    /// יומן שינויים, עם אינדקסים להיסטוריה של ישות אחת, ליומן המרכזי (הכול או לפי סוג, מהחדש לישן) ולמחיקת רשומות ישנות
    /// מ-90 יום.
    /// </summary>
    public void Configure(EntityTypeBuilder<AdminChangeLog> builder)
    {
        builder.Property(l => l.EntityType).HasMaxLength(100).IsRequired();
        builder.Property(l => l.Action).HasMaxLength(50).IsRequired();
        builder.Property(l => l.ChangedBy).HasMaxLength(FieldLengths.UserName).IsRequired();
        builder.Property(l => l.EntityName).HasMaxLength(FieldLengths.Name);
        builder.HasIndex(l => new { l.EntityType, l.EntityId, l.ChangedAt }).IsDescending(false, false, true);
        builder.HasIndex(l => l.ChangedAt);
        builder.HasIndex(l => new { l.EntityType, l.ChangedAt });
    }
}

internal sealed class UrlRedirectConfiguration : IEntityTypeConfiguration<UrlRedirect>
{
    /// <summary>הפניות 301, עם כתובת ישנה ייחודית.</summary>
    public void Configure(EntityTypeBuilder<UrlRedirect> builder)
    {
        builder.Property(r => r.OldPath).HasMaxLength(FieldLengths.Url).IsRequired();
        builder.Property(r => r.NewPath).HasMaxLength(FieldLengths.Url).IsRequired();
        builder.HasIndex(r => r.OldPath).IsUnique();
    }
}

internal sealed class EmailOutboxMessageConfiguration : IEntityTypeConfiguration<EmailOutboxMessage>
{
    /// <summary>תור המיילים בטבלה EmailOutbox, עם אינדקס להודעות הבאות לשליחה.</summary>
    public void Configure(EntityTypeBuilder<EmailOutboxMessage> builder)
    {
        builder.ToTable("EmailOutbox");
        builder.Property(m => m.To).HasMaxLength(FieldLengths.Email).IsRequired();
        builder.Property(m => m.Template).HasMaxLength(100).IsRequired();
        builder.Property(m => m.PayloadJson).IsRequired();
        builder.Property(m => m.LastError).HasMaxLength(2000);
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt });
    }
}
