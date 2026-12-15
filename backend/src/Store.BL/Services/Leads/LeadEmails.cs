using System.Globalization;
using Store.BL.Domain;
using Store.DAL.Entities;
using Store.DAL.Repositories;

namespace Store.BL.Services.Leads;

/// <summary>הנתונים למייל "פנייה חדשה" לחנות (F10, F11). כל הערכים כטקסט; התבנית מקודדת אותם ל-HTML.</summary>
public static class LeadEmails
{
    /// <summary>
    /// סוג הפנייה בעברית, פרטי הקשר (לאן לחזור), המוצר והבחירות, עיר ומידות, ההודעה, קישור למוצר ולפנייה בניהול, וסימון
    /// ספאם.
    /// </summary>
    public static Dictionary<string, string> StoreNotification(Lead lead, LeadProductRow? product,
        IReadOnlyDictionary<string, string>? options, string publicBaseUrl)
    {
        var baseUrl = publicBaseUrl.TrimEnd('/');
        return new Dictionary<string, string>
        {
            ["typeLabel"] = lead.Type switch
            {
                LeadType.Question => "שאלה על מוצר",
                LeadType.Quote => "בקשה להצעת מחיר",
                _ => "פנייה מצור קשר",
            },
            ["spam"] = lead.IsSpam ? "true" : "false",
            ["name"] = lead.Name,
            ["phone"] = lead.Phone,
            ["email"] = lead.Email ?? "",
            ["productName"] = product?.Name ?? "",
            ["options"] = options is null ? "" : string.Join(", ", options.Select(o => $"{o.Key}: {o.Value}")),
            ["city"] = lead.City ?? "",
            ["dimensions"] = lead.DesiredDimensions ?? "",
            ["message"] = lead.Message ?? "",
            ["productUrl"] = product is null ? "" : $"{baseUrl}{ProductPaths.Prefix}{product.Slug}",
            // רשימת הפניות: המזהה של הפנייה עוד לא ידוע כאן, כי המייל נכנס לתור באותה שמירה של הפנייה.
            ["adminUrl"] = $"{baseUrl}/admin/leads",
            ["receivedAt"] = IsraelTime.FromUtc(lead.ConsentAt).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
        };
    }
}
