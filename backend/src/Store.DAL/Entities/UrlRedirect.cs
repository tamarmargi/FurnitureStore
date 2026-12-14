namespace Store.DAL.Entities;

/// <summary>הפניית 301 מכתובת ישנה לחדשה: אחרי שינוי Slug, מחיקת מוצר או קטגוריה, או מעבר מאתר קודם (F36).</summary>
public class UrlRedirect
{
    public int Id { get; set; }
    public string OldPath { get; set; } = "";
    public string NewPath { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
