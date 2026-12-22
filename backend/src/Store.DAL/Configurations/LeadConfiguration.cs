using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Store.DAL.Entities;

namespace Store.DAL.Configurations;

internal sealed class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    /// <summary>פניות, עם אינדקסים לרשימה בניהול (סטטוס ותאריך, תאריך, טלפון). מוצר שנמחק לא מוחק את הפנייה.</summary>
    public void Configure(EntityTypeBuilder<Lead> builder)
    {
        builder.Property(l => l.Name).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(l => l.NormalizedName).HasMaxLength(FieldLengths.Name).IsRequired();
        builder.Property(l => l.Phone).HasMaxLength(FieldLengths.Phone).IsRequired();
        builder.Property(l => l.Email).HasMaxLength(FieldLengths.Email);
        builder.Property(l => l.Message).HasMaxLength(4000);
        builder.Property(l => l.OptionsSnapshot).HasMaxLength(2000);
        builder.Property(l => l.City).HasMaxLength(FieldLengths.City);
        builder.Property(l => l.DesiredDimensions).HasMaxLength(200);
        builder.Property(l => l.InternalNote).HasMaxLength(2000);
        builder.Property(l => l.RowVersion).IsRowVersion();

        builder.HasOne(l => l.Product)
            .WithMany()
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(l => new { l.Status, l.CreatedAt }).IsDescending(false, true);
        builder.HasIndex(l => l.ProductId);
        // הרשימה בניהול (D66): כל הפניות לפי תאריך, וחיפוש לפי תחילת הטלפון.
        builder.HasIndex(l => new { l.CreatedAt, l.Id });
        builder.HasIndex(l => l.Phone);
    }
}
