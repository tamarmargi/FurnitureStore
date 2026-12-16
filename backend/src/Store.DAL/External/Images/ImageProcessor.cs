using SkiaSharp;

namespace Store.DAL.External.Images;

/// <summary>מה נמצא בקובץ שהועלה: תמונה בפורמט מותר ובגודל סביר, או הסיבה שהוא נדחה.</summary>
public enum ImageCheck { Ok, NotAnImage, UnsupportedFormat, TooLarge }

/// <summary>גודל אחד של התמונה אחרי עיבוד: הרוחב, הגובה ותוכן ה-WebP.</summary>
public sealed record ImageSize(int Width, int Height, byte[] Webp);

/// <summary>
/// עיבוד תמונות שהועלו (T-53, F06): בדיקה שהקובץ הוא באמת JPEG, PNG או WebP (לפי התוכן, לא לפי הסיומת), סיבוב לפי
/// ה-EXIF, הקטנה לכמה רוחבים והמרה ל-WebP בצבעי sRGB. ההמרה מוחקת גם את המטא-דאטה (למשל מיקום GPS מהטלפון).
/// </summary>
public interface IImageProcessor
{
    /// <summary>בודק את הכותרת של הקובץ בלי לפענח את כל התמונה.</summary>
    ImageCheck Check(byte[] content);

    /// <summary>
    /// הגדלים לפי הרוחבים המבוקשים, מהקטן לגדול. תמונה צרה מהרוחב לא מוגדלת: במקומו נוצר גודל ברוחב המקורי.
    /// זורק ArgumentException כשהקובץ לא עובר את Check, פגום, או שאחד הגדלים חורג ממגבלות WebP.
    /// </summary>
    IReadOnlyList<ImageSize> Resize(byte[] content, IReadOnlyList<int> widths);
}

/// <summary>מימוש עם SkiaSharp (רישיון MIT), שרץ גם על Windows וגם על Linux.</summary>
public sealed class SkiaImageProcessor : IImageProcessor
{
    /// <summary>עד 50 מגה-פיקסל, כדי שקובץ קטן שמתפענח לתמונה ענקית לא ימלא את הזיכרון.</summary>
    public const long MaxPixels = 50_000_000;

    /// <summary>הצד הארוך ביותר ש-WebP יכול לשמור.</summary>
    public const int MaxWebpSide = 16383;

    private const int WebpQuality = 82;

    /// <summary>הפורמט והמידות מהכותרת.</summary>
    public ImageCheck Check(byte[] content)
    {
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return ImageCheck.NotAnImage;
        }

        if (codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp))
        {
            return ImageCheck.UnsupportedFormat;
        }

        var (width, height) = (codec.Info.Width, codec.Info.Height);
        return (long)width * height > MaxPixels || width > MaxWebpSide || height > MaxWebpSide
            ? ImageCheck.TooLarge
            : ImageCheck.Ok;
    }

    /// <summary>
    /// פענוח אחד, כבר בגודל מוקטן כשאפשר (JPEG מתפענח ב-1/2, 1/4, 1/8 כמעט בלי זיכרון), בצבעי sRGB; סיבוב לפי ה-EXIF;
    /// ואז הקטנה איכותית (Mipmap) לכל רוחב.
    /// </summary>
    public IReadOnlyList<ImageSize> Resize(byte[] content, IReadOnlyList<int> widths)
    {
        if (Check(content) != ImageCheck.Ok)
        {
            throw new ArgumentException("Not a supported image.", nameof(content));
        }

        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        var origin = codec.EncodedOrigin;
        var swap = Swaps(origin);
        var uprightWidth = swap ? codec.Info.Height : codec.Info.Width;
        var largest = Math.Min(uprightWidth, widths.Max());

        // הקטנה כבר בפענוח, כל עוד נשאר לפחות הרוחב הגדול שצריך.
        var scaled = codec.GetScaledDimensions((float)largest / uprightWidth);
        var info = (swap ? scaled.Height : scaled.Width) >= largest
            ? new SKImageInfo(scaled.Width, scaled.Height)
            : new SKImageInfo(codec.Info.Width, codec.Info.Height);
        info = info.WithColorType(SKImageInfo.PlatformColorType).WithAlphaType(SKAlphaType.Premul)
            .WithColorSpace(SKColorSpace.CreateSrgb());

        using var decoded = SKBitmap.Decode(codec, info) ?? throw new ArgumentException("The image data is corrupt.", nameof(content));
        using var oriented = origin == SKEncodedOrigin.TopLeft ? null : Orient(decoded, origin);
        var upright = oriented ?? decoded;
        upright.SetImmutable();

        var targets = widths.Where(w => w < upright.Width).Append(Math.Min(upright.Width, widths.Max())).Distinct().Order();
        var sizes = new List<ImageSize>();
        foreach (var width in targets)
        {
            var height = Math.Max(1, (int)Math.Round((double)upright.Height * width / upright.Width));
            if (height > MaxWebpSide)
            {
                throw new ArgumentException("The image is too tall for its width.", nameof(content));
            }

            using var resized = width == upright.Width
                ? null
                : upright.Resize(new SKImageInfo(width, height, upright.ColorType, upright.AlphaType, upright.ColorSpace),
                      new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
                  ?? throw new ArgumentException("The image could not be resized.", nameof(content));
            using var image = SKImage.FromBitmap(resized ?? upright);
            using var webp = image.Encode(SKEncodedImageFormat.Webp, WebpQuality)
                             ?? throw new ArgumentException("The image could not be encoded.", nameof(content));
            sizes.Add(new ImageSize(width, height, webp.ToArray()));
        }

        return sizes;
    }

    /// <summary>
    /// תמונה ישרה לפי כיוון הצילום שב-EXIF (למשל טלפון שצילם לאורך), כביטמפ חדש באותו פורמט צבע. ציבורי לבדיקות: לכל
    /// אחד משמונת הכיוונים יש מיפוי פיקסלים מוגדר בתקן EXIF.
    /// </summary>
    public static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        var (w, h) = (source.Width, source.Height);
        var result = new SKBitmap(new SKImageInfo(Swaps(origin) ? h : w, Swaps(origin) ? w : h, source.ColorType,
            source.AlphaType, source.ColorSpace));
        using var canvas = new SKCanvas(result);
        // ביטמפ חדש לא מאופס: בלי זה פיקסלים שקופים היו מתערבבים עם תוכן זיכרון קודם.
        canvas.Clear(SKColors.Transparent);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: // היפוך אופקי
                canvas.Scale(-1, 1, w / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight: // 180 מעלות
                canvas.RotateDegrees(180, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.BottomLeft: // היפוך אנכי
                canvas.Scale(1, -1, 0, h / 2f);
                break;
            case SKEncodedOrigin.LeftTop: // (x,y) → (y,x)
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop: // 90 מעלות עם כיוון השעון: (x,y) → (h-y, x)
                canvas.Translate(h, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom: // (x,y) → (h-y, w-x)
                canvas.Translate(h, w);
                canvas.RotateDegrees(90);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom: // 90 מעלות נגד כיוון השעון: (x,y) → (y, w-x)
                canvas.Translate(0, w);
                canvas.RotateDegrees(-90);
                break;
        }

        using var image = SKImage.FromBitmap(source);
        using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
        return result;
    }

    /// <summary>כיוונים שבהם הרוחב והגובה מתחלפים (סיבוב של 90 מעלות).</summary>
    private static bool Swaps(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
}
