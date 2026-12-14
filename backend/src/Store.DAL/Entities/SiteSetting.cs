namespace Store.DAL.Entities;

/// <summary>הגדרה של האתר לפי מפתח: כתובת, שעות פתיחה, טלפון, פס ההודעה העליון (F28).</summary>
public class SiteSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
