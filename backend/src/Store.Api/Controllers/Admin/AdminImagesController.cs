using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Store.BL.Dtos.Images;
using Store.BL.Services.Account;
using Store.BL.Services.Images;

namespace Store.Api.Controllers.Admin;

/// <summary>העלאת תמונות לממשק הניהול (T-53, D40). למנהלת בלבד.</summary>
[ApiController]
[Route("api/admin/images")]
[Authorize(Policy = AuthConstants.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminImagesController(IImageUploadService images) : ControllerBase
{
    /// <summary>עד 10 קבצים של 20MB, ועוד מקום לשאר הטופס.</summary>
    private const long MaxRequestBytes = ImageUploadService.MaxFiles * ImageUploadService.MaxFileBytes + 1024 * 1024;

    /// <summary>
    /// העלאה ב-multipart/form-data (שדה files, כמה פעמים) לתיקייה <c>?folder=products</c>. 200 עם הכתובות והגדלים של כל
    /// תמונה לפי הסדר, או 400 כשקובץ אינו תמונה, גדול מדי, או שהתיקייה לא מוכרת.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    public async Task<ActionResult<IReadOnlyList<UploadedImageDto>>> Upload([FromQuery] string? folder,
        [FromForm] List<IFormFile>? files, CancellationToken ct) =>
        Ok(await images.UploadAsync(folder,
            (files ?? []).Select(f => new UploadImageFile(f.Length, f.OpenReadStream)).ToList(), ct));
}
