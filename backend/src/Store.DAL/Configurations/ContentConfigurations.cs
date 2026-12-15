using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class BannerConfiguration : IEntityTypeConfiguration<Banner>
{
    /// <summary>באנרים בדף הבית, לפי סדר הצגה.</summary>
    public void Configure(EntityTypeBuilder<Banner> builder)
    {
        builder.Property(b => b.Title).HasMaxLength(FieldLengths.Name);
        builder.Property(b => b.Text).HasMaxLength(FieldLengths.ShortText);
        builder.Property(b => b.ButtonText).HasMaxLength(100);
        builder.Property(b => b.LinkUrl).HasMaxLength(FieldLengths.Url);
        builder.Property(b => b.DesktopImageUrl).HasMaxLength(FieldLengths.Url).IsRequired();
        builder.Property(b => b.MobileImageUrl).HasMaxLength(FieldLengths.Url).IsRequired();
        builder.Property(b => b.RowVersion).IsRowVersion();
        builder.HasIndex(b => new { b.IsActive, b.SortOrder });
    }
}

internal sealed class SiteSettingConfiguration : IEntityTypeConfiguration<SiteSetting>
{
    /// <summary>הגדרות האתר לפי מפתח טקסט.</summary>
    public void Configure(EntityTypeBuilder<SiteSetting> builder)
    {
        builder.HasKey(s => s.Key);
        builder.Property(s => s.Key).HasMaxLength(100);
        builder.Property(s => s.Value).IsRequired();
        builder.Property(s => s.UpdatedBy).HasMaxLength(FieldLengths.UserName);
        builder.Property(s => s.RowVersion).IsRowVersion();
    }
}

internal sealed class ContentPageConfiguration : IEntityTypeConfiguration<ContentPage>
{
    /// <summary>
    /// עמודי תוכן עם Slug ייחודי. חמשת העמודים הקבועים (D35) נוצרים כבר ב-Migration, ריקים, והמנהלת רק עורכת אותם.
    /// </summary>
    public void Configure(EntityTypeBuilder<ContentPage> builder)
    {
        builder.Property(p => p.Slug).HasMaxLength(FieldLengths.Slug).IsRequired();
        builder.Property(p => p.Title).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(p => p.Html).IsRequired();
        builder.Property(p => p.SeoTitle).HasMaxLength(FieldLengths.SeoTitle);
        builder.Property(p => p.SeoDescription).HasMaxLength(FieldLengths.SeoDescription);
        builder.Property(p => p.UpdatedBy).HasMaxLength(FieldLengths.UserName);
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.HasIndex(p => p.Slug).IsUnique();

        var created = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);
        builder.HasData(ContentPageSlugs.All.Select((page, i) => new ContentPage
        {
            Id = i + 1,
            Slug = page.Slug,
            Title = page.Title,
            Html = "",
            CreatedAt = created,
            UpdatedAt = created,
        }));
    }
}
