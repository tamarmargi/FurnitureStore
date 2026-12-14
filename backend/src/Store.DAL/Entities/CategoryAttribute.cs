namespace Store.DAL.Entities;

/// <summary>שיוך מאפיין לקטגוריה, ואיך הוא מתנהג בה: חובה, מסנן, סוג שימוש (D17) ותצוגה במפרט.</summary>
public class CategoryAttribute
{
    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;
    public int AttributeId { get; set; }
    public CatalogAttribute Attribute { get; set; } = null!;
    public bool IsRequired { get; set; }
    public bool IsFilter { get; set; }
    public AttributeUsage Usage { get; set; }
    public bool ShowInSpecs { get; set; } = true;
    public int SortOrder { get; set; }
}
