using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;
using Store.BL.Dtos.Images;
using Store.Tests.Domain;

namespace Store.Tests.Integration;

/// <summary>העלאת תמונות בניהול (T-53, D40) מול ה-API, עם אחסון בתיקייה זמנית.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AdminImagesApiTests(ApiFixture fixture) : IAsyncLifetime
{
    private HttpClient _admin = null!;

    /// <summary>דפדפן מנהלת.</summary>
    public async Task InitializeAsync() => _admin = await fixture.CreateAdminClientAsync();

    /// <summary>סוגר את דפדפן המנהלת.</summary>
    public Task DisposeAsync()
    {
        _admin.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>טופס עם הקבצים בשדה files.</summary>
    private static MultipartFormDataContent Form(params (string Name, byte[] Content)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, content) in files)
        {
            var part = new ByteArrayContent(content);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(part, "files", name);
        }

        return form;
    }

    /// <summary>טופס בלי קבצים, רק עם שדה טקסט.</summary>
    private static MultipartFormDataContent NoFiles() => new() { { new StringContent("x"), "note" } };

    /// <summary>
    /// שתי תמונות: לכל אחת גדלים לפי הסדר ב-/media/products, הקובץ נשמר בתיקייה ומוגש כ-WebP עם Cache ארוך.
    /// </summary>
    [Fact]
    public async Task Upload_SavesSizesAndServesThem()
    {
        var response = await _admin.PostAsync("/api/admin/images?folder=products", Form(
            ("sofa.jpg", ImageProcessorTests.Image(2000, 1500, SKEncodedImageFormat.Jpeg)),
            ("chair.png", ImageProcessorTests.Image(700, 700))));

        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var images = (await response.Content.ReadFromJsonAsync<List<UploadedImageDto>>())!;
        Assert.Equal(2, images.Count);
        Assert.Equal([400, 800, 1600], images[0].Sizes.Select(s => s.Width));
        Assert.Equal((1600, 1200), (images[0].Width, images[0].Height));
        Assert.Equal([400, 700], images[1].Sizes.Select(s => s.Width));
        Assert.Equal(images[0].Sizes[^1].Url, images[0].Url);
        Assert.StartsWith($"/media/products/{DateTime.UtcNow:yyyy}/", images[0].Url);
        Assert.EndsWith("-1600.webp", images[0].Url);

        var path = Path.Combine(ApiFixture.ImagesPath, images[0].Url["/media/".Length..].Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(path));

        using var guest = fixture.Factory.CreateClient();
        var served = await guest.GetAsync(images[1].Sizes[0].Url);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/webp", served.Content.Headers.ContentType?.MediaType);
        Assert.Contains("immutable", served.Headers.CacheControl?.ToString());
    }

    /// <summary>קובץ שאינו תמונה, GIF, תיקייה לא מוכרת ובקשה בלי קבצים: 400 עם השדה; שום קובץ לא נשמר מבקשה כזו.</summary>
    [Fact]
    public async Task Upload_Invalid_Returns400()
    {
        var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
        var before = Directory.Exists(ApiFixture.ImagesPath)
            ? Directory.GetFiles(ApiFixture.ImagesPath, "*", SearchOption.AllDirectories).Length
            : 0;

        foreach (var (url, form, field) in new[]
        {
            ("/api/admin/images?folder=products", Form(("ok.png", ImageProcessorTests.Image(50, 50)), ("doc.png", "hello"u8.ToArray())), "files[1]"),
            ("/api/admin/images?folder=products", Form(("anim.gif", gif)), "files[0]"),
            ("/api/admin/images?folder=secret", Form(("ok.png", ImageProcessorTests.Image(50, 50))), "folder"),
            ("/api/admin/images?folder=products", NoFiles(), "files"),
        })
        {
            var response = await _admin.PostAsync(url, form);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty(field, out _), doc.RootElement.ToString());
        }

        var after = Directory.Exists(ApiFixture.ImagesPath)
            ? Directory.GetFiles(ApiFixture.ImagesPath, "*", SearchOption.AllDirectories).Length
            : 0;
        Assert.Equal(before, after);
    }

    /// <summary>אורח 401.</summary>
    [Fact]
    public async Task Guest_IsRejected()
    {
        using var guest = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await guest.PostAsync("/api/admin/images?folder=products", Form(("a.png", ImageProcessorTests.Image(5, 5))))).StatusCode);
    }
}
