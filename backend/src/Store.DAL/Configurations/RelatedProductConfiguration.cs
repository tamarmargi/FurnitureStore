using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class RelatedProductConfiguration : IEntityTypeConfiguration<RelatedProduct>
{
    /// <summary>
    /// קישור בין שני מוצרים. רק הצד הראשון נמחק אוטומטית; את הקישורים אל מוצר שנמחק מוחק ה-Repository,
    /// כי SQL Server לא מאפשר שני מסלולי Cascade לאותה טבלה.
    /// </summary>
    public void Configure(EntityTypeBuilder<RelatedProduct> builder)
    {
        builder.HasKey(r => new { r.ProductId, r.RelatedProductId, r.Type });

        builder.HasOne(r => r.Product)
            .WithMany(p => p.RelatedProducts)
            .HasForeignKey(r => r.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(r => r.Related)
            .WithMany()
            .HasForeignKey(r => r.RelatedProductId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => r.RelatedProductId);
    }
}
