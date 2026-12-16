namespace Store.DAL.External.Images;

/// <summary>
/// אחסון קבצי התמונות (T-53, F06): תיקייה על השרת עכשיו, S3 עם CDN בשרת האמיתי (T-71). השירותים לא יודעים איפה הקובץ
/// נשמר, רק מקבלים את הכתובת הציבורית שלו.
/// </summary>
public interface IImageStorage
{
    /// <summary>
    /// שומר קובץ לפי מפתח (נתיב יחסי כמו products/2026/12/abc-800.webp) ומחזיר את הכתובת הציבורית שלו. מפתח קיים נדרס.
    /// </summary>
    Task<string> SaveAsync(string key, byte[] content, string contentType, CancellationToken ct);
}

/// <summary>הגדרות האחסון, מ-appsettings (Images).</summary>
public sealed record ImageStorageOptions
{
    public const string SectionName = "Images";

    /// <summary>Local (ברירת מחדל) או S3.</summary>
    public string Provider { get; init; } = "Local";

    /// <summary>התיקייה על השרת (Local). נתיב יחסי מתחיל מתיקיית האפליקציה.</summary>
    public string LocalPath { get; init; } = "media";

    /// <summary>
    /// הכתובת הציבורית שלפניה מוסיפים את המפתח: /media ב-Local, או כתובת ה-CDN (https://cdn.example.com) ב-S3.
    /// </summary>
    public string PublicBaseUrl { get; init; } = "/media";

    /// <summary>שם ה-Bucket ב-S3. ההרשאות מגיעות מהסביבה (IAM Role), לא מקובץ ההגדרות.</summary>
    public string? S3Bucket { get; init; }

    /// <summary>האזור של ה-Bucket, למשל eu-central-1.</summary>
    public string? S3Region { get; init; }
}
