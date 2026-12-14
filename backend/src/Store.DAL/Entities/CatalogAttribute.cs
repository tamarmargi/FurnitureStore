namespace Store.DAL.Entities;

/// <summary>
/// מאפיין בספריית המאפיינים המשותפת לכל האתר (טבלה Attributes). נקרא CatalogAttribute כדי לא להתנגש ב-System.Attribute.
/// </summary>
public class CatalogAttribute : ITimestamped
{
    public int Id { get; set; }
    /// <summary>מזהה קבוע באנגלית, למשל doors_count. לא משתנה אחרי היצירה.</summary>
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public AttributeDataType DataType { get; set; }
    /// <summary>יחידה, רק למאפיין מספרי: ס"מ, ק"ג.</summary>
    public string? Unit { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<AttributeOption> Options { get; set; } = [];
}
