namespace Store.DAL.Entities;

/// <summary>ערך לבחירה במאפיין, למשל "אפור" או "90/190". אפשר עיגול צבע או תמונה של החומר (F07).</summary>
public class AttributeOption
{
    public int Id { get; set; }
    public int AttributeId { get; set; }
    public CatalogAttribute Attribute { get; set; } = null!;
    public string Label { get; set; } = "";
    public int SortOrder { get; set; }
    public string? HexColor { get; set; }
    public string? SwatchUrl { get; set; }
    /// <summary>false = ערך שהוסתר: לא מוצע בטפסים חדשים, אבל נשאר במוצרים שכבר משתמשים בו (D37).</summary>
    public bool IsActive { get; set; } = true;
}
