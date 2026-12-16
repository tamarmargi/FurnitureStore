namespace Store.BL.Dtos.Images;

/// <summary>
/// תמונה שהועלתה. Url = הגודל הגדול ביותר, ואותו שומרים בשדה התמונה (מוצר, באנר וכו'). Sizes = כל הגדלים מהקטן לגדול,
/// ל-srcset באתר (כרטיס, עמוד מוצר, הגדלה).
/// </summary>
public sealed record UploadedImageDto(string Url, int Width, int Height, IReadOnlyList<ImageSizeDto> Sizes);

/// <summary>גודל אחד של תמונה: רוחב, גובה וכתובת.</summary>
public sealed record ImageSizeDto(int Width, int Height, string Url);
