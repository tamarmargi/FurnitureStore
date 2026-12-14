using Microsoft.EntityFrameworkCore;

namespace Store.DAL;

/// <summary>
/// ה-DbContext של החנות. כל ישות מוגדרת בקובץ משלה בתיקייה Configurations, ונטענת כאן אוטומטית.
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    /// <summary>טוען את כל הגדרות הישויות (IEntityTypeConfiguration) מהפרויקט הזה.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
