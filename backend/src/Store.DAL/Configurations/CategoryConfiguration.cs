using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <summary>עץ קטגוריות: Slug ייחודי בתוך אותו אב, וקטגוריה עם תתי-קטגוריות לא נמחקת בטעות.</summary>
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(c => c.Slug).HasMaxLength(FieldLengths.Slug).IsRequired();
        builder.Property(c => c.ImageUrl).HasMaxLength(FieldLengths.Url);
        builder.Property(c => c.BannerUrl).HasMaxLength(FieldLengths.Url);
        builder.Property(c => c.TopText).HasMaxLength(2000);
        builder.Property(c => c.SeoTitle).HasMaxLength(FieldLengths.SeoTitle);
        builder.Property(c => c.SeoDescription).HasMaxLength(FieldLengths.SeoDescription);
        builder.Property(c => c.RowVersion).IsRowVersion();

        builder.HasOne(c => c.Parent)
            .WithMany(c => c.Children)
            .HasForeignKey(c => c.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // בלי Filter: גם קטגוריות ראשיות (ParentId = null) חייבות Slug ייחודי ביניהן.
        builder.HasIndex(c => new { c.ParentId, c.Slug }).IsUnique().HasFilter(null);
        builder.HasIndex(c => new { c.ParentId, c.SortOrder });
    }
}
