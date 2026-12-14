namespace Store.DAL.Entities;

/// <summary>
/// מייל שממתין לשליחה (Outbox). נכתב באותה טרנזקציה של הפעולה, ומשימת רקע שולחת אותו ומנסה שוב בכישלון.
/// </summary>
public class EmailOutboxMessage
{
    public long Id { get; set; }
    public string To { get; set; } = "";
    public string Template { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    public EmailStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public DateTime? SentAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
