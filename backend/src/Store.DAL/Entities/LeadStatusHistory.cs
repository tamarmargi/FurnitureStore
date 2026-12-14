namespace Store.DAL.Entities;

/// <summary>היסטוריית שינויי הסטטוס של פנייה: מי שינה ומתי.</summary>
public class LeadStatusHistory
{
    public long Id { get; set; }
    public int LeadId { get; set; }
    public Lead Lead { get; set; } = null!;
    public LeadStatus? PreviousStatus { get; set; }
    public LeadStatus NewStatus { get; set; }
    public DateTime ChangedAt { get; set; }
    public string ChangedBy { get; set; } = "";
}
