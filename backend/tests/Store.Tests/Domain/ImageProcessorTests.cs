using SkiaSharp;
using Store.DAL.External.Images;

namespace Store.Tests.Domain;

/// <summary>עיבוד תמונות שהועלו (T-53, D40): בדיקה לפי התוכן, הקטנה לשלושה רוחבים ו-WebP.</summary>
public sealed class ImageProcessorTests
{
    private static readonly int[] Widths = [400, 800, 1600];
    private readonly SkiaImageProcessor _processor = new();

    /// <summary>תמונה צבעונית בגודל נתון, בפורמט נתון.</summary>
    public static byte[] Image(int width, int height, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Teal);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>תמונה רחבה: שלושה גדלים לפי היחס המקורי, כולם WebP.</summary>
    [Fact]
    public void Resize_WideImage_ThreeWebpSizes()
    {
        var sizes = _processor.Resize(Image(2000, 1000, SKEncodedImageFormat.Jpeg), Widths);

        Assert.Equal([(400, 200), (800, 400), (1600, 800)], sizes.Select(s => (s.Width, s.Height)));
        Assert.All(sizes, s => Assert.Equal(SKEncodedImageFormat.Webp, SKCodec.Create(SKData.CreateCopy(s.Webp)).EncodedFormat));
    }

    /// <summary>תמונה צרה לא מוגדלת: הגודל הגדול הוא ברוחב המקורי.</summary>
    [Fact]
    public void Resize_NarrowImage_NotUpscaled() =>
        Assert.Equal([400, 600], _processor.Resize(Image(600, 600), Widths).Select(s => s.Width));

    /// <summary>JPEG, PNG ו-WebP עוברים; טקסט, GIF ותמונה ענקית נדחים.</summary>
    [Fact]
    public void Check_ByContent()
    {
        Assert.Equal(ImageCheck.Ok, _processor.Check(Image(10, 10)));
        Assert.Equal(ImageCheck.Ok, _processor.Check(Image(10, 10, SKEncodedImageFormat.Webp)));
        Assert.Equal(ImageCheck.NotAnImage, _processor.Check("not an image"u8.ToArray()));
        Assert.Equal(ImageCheck.UnsupportedFormat, _processor.Check(Gif));
        Assert.Equal(ImageCheck.TooLarge, _processor.Check(Image(10_000, 6_000, SKEncodedImageFormat.Jpeg)));
        Assert.Throws<ArgumentException>(() => _processor.Resize(Gif, Widths));
    }

    /// <summary>
    /// כל שמונת כיווני ה-EXIF לפי ההגדרה בתקן: לכל פיקסל ביעד, איזה פיקסל במקור. תמונה של 3x2 עם צבע שונה לכל פיקסל.
    /// </summary>
    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft)]
    [InlineData(SKEncodedOrigin.TopRight)]
    [InlineData(SKEncodedOrigin.BottomRight)]
    [InlineData(SKEncodedOrigin.BottomLeft)]
    [InlineData(SKEncodedOrigin.LeftTop)]
    [InlineData(SKEncodedOrigin.RightTop)]
    [InlineData(SKEncodedOrigin.RightBottom)]
    [InlineData(SKEncodedOrigin.LeftBottom)]
    public void Orient_MapsPixelsLikeExif(SKEncodedOrigin origin)
    {
        const int w = 3, h = 2;
        using var source = new SKBitmap(w, h);
        for (var x = 0; x < w; x++)
        {
            for (var y = 0; y < h; y++)
            {
                source.SetPixel(x, y, new SKColor((byte)(x * 80), (byte)(y * 120), 50));
            }
        }

        using var result = SkiaImageProcessor.Orient(source, origin);

        var swapped = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;
        Assert.Equal(swapped ? (h, w) : (w, h), (result.Width, result.Height));
        for (var x = 0; x < result.Width; x++)
        {
            for (var y = 0; y < result.Height; y++)
            {
                var (sx, sy) = origin switch
                {
                    SKEncodedOrigin.TopRight => (w - 1 - x, y),
                    SKEncodedOrigin.BottomRight => (w - 1 - x, h - 1 - y),
                    SKEncodedOrigin.BottomLeft => (x, h - 1 - y),
                    SKEncodedOrigin.LeftTop => (y, x),
                    SKEncodedOrigin.RightTop => (y, h - 1 - x),
                    SKEncodedOrigin.RightBottom => (w - 1 - y, h - 1 - x),
                    SKEncodedOrigin.LeftBottom => (w - 1 - y, x),
                    _ => (x, y),
                };
                Assert.Equal(source.GetPixel(sx, sy), result.GetPixel(x, y));
            }
        }
    }

    /// <summary>פיקסל שקוף נשאר שקוף אחרי סיבוב (הביטמפ החדש מאופס).</summary>
    [Fact]
    public void Orient_KeepsTransparency()
    {
        using var source = new SKBitmap(new SKImageInfo(4, 2, SKColorType.Rgba8888, SKAlphaType.Premul));
        source.Erase(SKColors.Transparent);

        using var result = SkiaImageProcessor.Orient(source, SKEncodedOrigin.RightTop);

        Assert.Equal(0, result.GetPixel(1, 3).Alpha);
    }

    /// <summary>תמונה צרה וגבוהה מעבר למגבלת WebP נדחית כבר בבדיקה.</summary>
    [Fact]
    public void Check_TooTall_IsTooLarge() =>
        Assert.Equal(ImageCheck.TooLarge, _processor.Check(Image(100, 17_000)));

    /// <summary>GIF של פיקסל אחד.</summary>
    private static readonly byte[] Gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
}
