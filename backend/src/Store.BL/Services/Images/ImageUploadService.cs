using Microsoft.Extensions.Logging;
using Store.BL.Dtos.Images;
using Store.DAL.External.Images;

namespace Store.BL.Services.Images;

/// <summary>קובץ שהועלה: הגודל שלו, ופונקציה שפותחת אותו לקריאה (אפשר לפתוח שוב).</summary>
public sealed record UploadImageFile(long Length, Func<Stream> Open);

/// <summary>
/// העלאת תמונות בממשק הניהול (T-53, F06, F26, D40): כל תמונה נבדקת לפי התוכן שלה, מוקטנת ל-400, 800 ו-1600 פיקסלים
/// ברוחב ונשמרת כ-WebP. הכתובת שחוזרת נכנסת לשדה התמונה של מוצר, באנר, קטגוריה, אולם התצוגה או ערך של מאפיין.
/// </summary>
public interface IImageUploadService
{
    /// <summary>
    /// מעלה עד 10 תמונות לתיקייה (products, banners, categories, showroom, swatches). קודם נבדקות כולן, ורק אם כולן
    /// תקינות הן נשמרות. קלט לא תקין זורק ValidationException עם הקובץ (files[i]) והסיבה.
    /// </summary>
    Task<IReadOnlyList<UploadedImageDto>> UploadAsync(string? folder, IReadOnlyList<UploadImageFile> files, CancellationToken ct);
}

/// <summary>מימוש מעל IImageProcessor ו-IImageStorage. שמות הקבצים ייחודיים (Guid), ולכן קובץ שנשמר לא משתנה לעולם.</summary>
public sealed class ImageUploadService(IImageProcessor processor, IImageStorage storage, ILogger<ImageUploadService> logger)
    : IImageUploadService
{
    public const int MaxFiles = 10;
    public const long MaxFileBytes = 20L * 1024 * 1024;
    public static readonly string[] Folders = ["products", "banners", "categories", "showroom", "swatches"];
    public static readonly int[] Widths = [400, 800, 1600];

    /// <summary>
    /// שני שלבים: כל הקבצים נבדקים ומעובדים (קובץ מקור אחד בזיכרון בכל רגע; נשמרים רק ה-WebP הקטנים), ורק אם כולם
    /// הצליחו הם נשמרים. כך קובץ פגום באמצע לא משאיר חלק מהתמונות שמורות.
    /// </summary>
    public async Task<IReadOnlyList<UploadedImageDto>> UploadAsync(string? folder, IReadOnlyList<UploadImageFile> files,
        CancellationToken ct)
    {
        var target = folder?.Trim().ToLowerInvariant();
        if (target is null || !Folders.Contains(target))
        {
            throw new Exceptions.ValidationException("folder", $"תיקייה לא מוכרת. אפשר: {string.Join(", ", Folders)}.");
        }

        if (files.Count is 0 or > MaxFiles)
        {
            throw new Exceptions.ValidationException("files", $"יש לבחור בין תמונה אחת ל-{MaxFiles} תמונות.");
        }

        var processed = new List<IReadOnlyList<ImageSize>>(files.Count);
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var field = $"files[{i}]";
            if (files[i].Length > MaxFileBytes)
            {
                throw new Exceptions.ValidationException(field, TooBigMessage);
            }

            var content = await ReadAsync(files[i], field, ct);
            var message = processor.Check(content) switch
            {
                ImageCheck.Ok => null,
                ImageCheck.UnsupportedFormat => "סוג התמונה לא נתמך. אפשר JPEG, PNG או WebP.",
                ImageCheck.TooLarge => "מידות התמונה גדולות מדי (עד 50 מגה-פיקסל, ועד 16,383 פיקסלים בכל צד).",
                _ => "הקובץ אינו תמונה. אפשר JPEG, PNG או WebP.",
            };
            if (message is not null)
            {
                throw new Exceptions.ValidationException(field, message);
            }

            try
            {
                processed.Add(processor.Resize(content, Widths));
            }
            catch (ArgumentException)
            {
                throw new Exceptions.ValidationException(field, "לא ניתן לעבד את התמונה: הקובץ פגום, או שהיא צרה וגבוהה מדי.");
            }
        }

        var uploaded = new List<UploadedImageDto>(files.Count);
        var now = DateTime.UtcNow;
        foreach (var sizes in processed)
        {
            var name = Guid.NewGuid().ToString("N");
            var saved = new List<ImageSizeDto>(sizes.Count);
            foreach (var size in sizes)
            {
                var key = $"{target}/{now:yyyy}/{now:MM}/{name}-{size.Width}.webp";
                saved.Add(new ImageSizeDto(size.Width, size.Height, await storage.SaveAsync(key, size.Webp, "image/webp", ct)));
            }

            var largest = saved[^1];
            uploaded.Add(new UploadedImageDto(largest.Url, largest.Width, largest.Height, saved));
        }

        logger.LogInformation("Uploaded {Count} images to {Folder}", uploaded.Count, target);
        return uploaded;
    }

    private const string TooBigMessage = "התמונה גדולה מדי (עד 20MB).";

    /// <summary>כל תוכן הקובץ, עד המגבלה (גם אם Length שגוי).</summary>
    private static async Task<byte[]> ReadAsync(UploadImageFile file, string field, CancellationToken ct)
    {
        await using var stream = file.Open();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxFileBytes)
        {
            throw new Exceptions.ValidationException(field, TooBigMessage);
        }

        return buffer.ToArray();
    }
}
