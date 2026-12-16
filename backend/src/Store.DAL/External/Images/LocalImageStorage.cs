namespace Store.DAL.External.Images;

/// <summary>
/// אחסון בתיקייה על השרת (פיתוח, ועד שיוגדר S3). ה-API מגיש את התיקייה ב-PublicBaseUrl (/media) עם Cache ארוך, כי שם
/// כל קובץ ייחודי ולא משתנה.
/// </summary>
public sealed class LocalImageStorage(string rootPath, string publicBaseUrl) : IImageStorage
{
    /// <summary>כותב לקובץ זמני ומעביר אותו למקומו, כדי שבקשה מקבילה לא תקרא קובץ חלקי.</summary>
    public async Task<string> SaveAsync(string key, byte[] content, string contentType, CancellationToken ct)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        var path = Path.GetFullPath(Path.Combine(root, key));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("The image key must stay inside the storage folder.", nameof(key));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        await File.WriteAllBytesAsync(temp, content, ct);
        File.Move(temp, path, overwrite: true);
        return $"{publicBaseUrl.TrimEnd('/')}/{key}";
    }
}
