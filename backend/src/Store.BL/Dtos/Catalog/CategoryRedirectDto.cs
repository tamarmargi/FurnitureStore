namespace Store.BL.Dtos.Catalog;

/// <summary>הנתיב הנוכחי של קטגוריה שעברה (D36), בלי "/category/" בהתחלה, למשל "bedroom/beds".</summary>
public sealed record CategoryRedirectDto(string Path);
