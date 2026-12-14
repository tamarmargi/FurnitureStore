using Store.DAL.Seeding;

namespace Store.BL.Services.Maintenance;

/// <summary>כמות נתוני הבדיקה: קטנה לפיתוח יומיומי, או מלאה לפי התוכנית למדידת ביצועים.</summary>
public enum DemoDataSize { Development, Full }

/// <summary>פעולות תחזוקה על המסד שמורצות משורת הפקודה: מיגרציות ונתוני בדיקה.</summary>
public interface IDatabaseMaintenance
{
    /// <summary>מעדכן את מבנה המסד לגרסה האחרונה.</summary>
    Task MigrateAsync(CancellationToken ct);

    /// <summary>מוחק ויוצר מחדש את נתוני הבדיקה (קטלוג, הזמנות, פניות, סלים וקופונים). לפיתוח בלבד.</summary>
    Task SeedDemoDataAsync(DemoDataSize size, CancellationToken ct);
}

/// <summary>מעביר את הפעולות לשכבת הנתונים, כדי שה-Api יכיר רק את ה-BL.</summary>
public sealed class DatabaseMaintenance(DatabaseMigrator migrator, DatabaseSeeder seeder) : IDatabaseMaintenance
{
    /// <summary>מריץ את המיגרציות.</summary>
    public Task MigrateAsync(CancellationToken ct) => migrator.MigrateAsync(ct);

    /// <summary>יוצר מחדש את נתוני הבדיקה בכמות שנבחרה.</summary>
    public Task SeedDemoDataAsync(DemoDataSize size, CancellationToken ct) =>
        seeder.SeedAsync(size == DemoDataSize.Full ? SeedOptions.Full : SeedOptions.Development, ct);
}
