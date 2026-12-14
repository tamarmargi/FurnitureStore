namespace Store.BL.Dtos.Catalog;

/// <summary>דוגמת צבע או בד בכרטיס: עיגול צבע (Hex) או תמונה קטנה של החומר.</summary>
public sealed record SwatchDto(int OptionId, string Label, string? HexColor, string? SwatchUrl);

/// <summary>
/// כרטיס מוצר ברשימה (F04, F08). MinPrice–MaxPrice הוא טווח המחיר הרגיל; Price הוא המחיר הנמוך שהלקוח משלם בפועל
/// (מבצע אם יש). CompareAtPrice הוא המחיר המקורי של אותה וריאציה, שמוצג מחוק, ו-Savings ההפרש ("חיסכון 1,330 ₪");
/// שניהם null כשהמחיר המוצג לא במבצע. במוצר "מחיר לפי הצעה" כל המחירים null.
/// Labels: New, BestSeller, CustomMade, Sale, OutOfStock.
/// </summary>
public sealed record ProductCardDto(
    int Id,
    string Name,
    string Slug,
    string? ImageUrl,
    bool IsPriceOnRequest,
    decimal? MinPrice,
    decimal? MaxPrice,
    decimal? Price,
    decimal? CompareAtPrice,
    decimal? Savings,
    bool IsOnSale,
    bool IsInStock,
    IReadOnlyList<string> Labels,
    IReadOnlyList<SwatchDto> Swatches);
