namespace Store.DAL.Entities;

/// <summary>
/// הגדרה של האתר לפי מפתח (F28). Value = JSON: "store.details" (כתובת, טלפון, שעות פתיחה, תמונות אולם התצוגה) ו-
/// "site.topBar" (ההודעות בפס העליון). RowVersion מונע ששתי מנהלות ידרסו זו את זו.
/// </summary>
public class SiteSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
