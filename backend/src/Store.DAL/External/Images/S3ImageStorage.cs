using Amazon.S3;
using Amazon.S3.Model;

namespace Store.DAL.External.Images;

/// <summary>
/// אחסון ב-Amazon S3, מאחורי CDN (T-53, מופעל ב-T-71 עם Images:Provider=S3). הקובץ נשמר עם Cache ארוך, כי שם כל קובץ
/// ייחודי; הכתובת הציבורית היא של ה-CDN (PublicBaseUrl), לא של ה-Bucket.
/// </summary>
public sealed class S3ImageStorage(IAmazonS3 s3, string bucket, string publicBaseUrl) : IImageStorage
{
    /// <summary>PutObject אחד לכל קובץ.</summary>
    public async Task<string> SaveAsync(string key, byte[] content, string contentType, CancellationToken ct)
    {
        using var stream = new MemoryStream(content, writable: false);
        var request = new PutObjectRequest
        {
            BucketName = bucket,
            Key = key,
            InputStream = stream,
            ContentType = contentType,
        };
        request.Headers.CacheControl = "public, max-age=31536000, immutable";
        await s3.PutObjectAsync(request, ct);
        return $"{publicBaseUrl.TrimEnd('/')}/{key}";
    }
}
