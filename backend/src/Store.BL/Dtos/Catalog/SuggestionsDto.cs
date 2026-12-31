namespace Store.BL.Dtos.Catalog;

/// <summary>פרמטר ההשלמה האוטומטית: מה שהלקוח הקליד בשורת החיפוש עד עכשיו (לפחות 2 תווים).</summary>
public sealed class SuggestQuery
{
    public const int MinLength = 2;
    public const int MaxResults = 6;

    public string? Q { get; set; }
}

/// <summary>מוצר בהשלמה האוטומטית: שם, תמונה ומחיר (F02). Price null = "מחיר לפי הצעה".</summary>
public sealed record ProductSuggestionDto(int Id, string Name, string Slug, string? ImageUrl, decimal? Price, bool IsPriceOnRequest);

/// <summary>קטגוריה בהשלמה האוטומטית, עם הנתיב שלה לקישור לעמוד הקטגוריה.</summary>
public sealed record CategorySuggestionDto(int Id, string Name, string Path);

/// <summary>
/// תשובת ההשלמה: עד 6 מוצרים, וקטגוריות ששמן מתאים לחיפוש. CorrectedQuery = החיפוש אחרי תיקון שגיאת כתיב, כשהחיפוש
/// כפי שהוקלד לא מצא כלום והתוצאות הן של החיפוש המתוקן (F02); אחרת null.
/// </summary>
public sealed record SuggestionsDto(
    IReadOnlyList<ProductSuggestionDto> Products,
    IReadOnlyList<CategorySuggestionDto> Categories,
    string? CorrectedQuery = null);
