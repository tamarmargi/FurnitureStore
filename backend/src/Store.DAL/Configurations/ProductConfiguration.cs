using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    /// <summary>
    /// מוצר: מק"ט ו-Slug ייחודיים (מק"ט ריק מותר בטיוטה, D39, ולכן לא נכלל באינדקס הייחודי), ואינדקסים לסינון ולמיון בקטלוג (מחיר אפקטיבי, הכי נמכרים, חדש).
    /// אינדקס ה-Full-Text על SearchText נוצר במיגרציה AddProductSearch (T-13), כי EF Core לא מגדיר אינדקסים כאלה.
    /// </summary>
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(p => p.Sku).HasMaxLength(FieldLengths.Sku).IsRequired();
        builder.Property(p => p.NormalizedSku).HasMaxLength(FieldLengths.Sku).IsRequired();
        builder.Property(p => p.Slug).HasMaxLength(FieldLengths.Slug).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(p => p.ShortLine).HasMaxLength(FieldLengths.ShortText);
        builder.Property(p => p.VideoUrl).HasMaxLength(FieldLengths.Url);
        builder.Property(p => p.SeoTitle).HasMaxLength(FieldLengths.SeoTitle);
        builder.Property(p => p.SeoDescription).HasMaxLength(FieldLengths.SeoDescription);
        builder.Property(p => p.UpdatedBy).HasMaxLength(FieldLengths.UserName);
        builder.Property(p => p.SearchText).HasMaxLength(1000).IsRequired();
        builder.Property(p => p.RowVersion).IsRowVersion();

        builder.HasOne(p => p.Brand)
            .WithMany()
            .HasForeignKey(p => p.BrandId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.PrimaryCategory)
            .WithMany()
            .HasForeignKey(p => p.PrimaryCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(p => p.NormalizedSku).IsUnique().HasFilter("[NormalizedSku] <> N''");
        builder.HasIndex(p => p.Slug).IsUnique();
        builder.HasIndex(p => new { p.Status, p.EffectiveMinPrice });
        builder.HasIndex(p => new { p.Status, p.SalesCount }).IsDescending(false, true);
        builder.HasIndex(p => new { p.Status, p.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(p => p.BrandId);
        builder.HasIndex(p => p.PrimaryCategoryId);
    }
}
