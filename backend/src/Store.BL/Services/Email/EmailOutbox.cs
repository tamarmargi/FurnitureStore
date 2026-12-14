using System.Text.Json;
using Store.DAL.Repositories;

namespace Store.BL.Services.Email;

/// <summary>הכנסת מיילים לתור. השליחה עצמה מתבצעת ברקע (EmailOutboxProcessor).</summary>
public interface IEmailOutbox
{
    /// <summary>מוסיף מייל לתור עם התבנית והנתונים שלה.</summary>
    Task EnqueueAsync(string to, string template, IReadOnlyDictionary<string, string> data, CancellationToken ct);
}

/// <summary>מימוש התור: שומר את הנתונים כ-JSON בטבלה EmailOutbox.</summary>
public sealed class EmailOutbox(IEmailOutboxRepository repository) : IEmailOutbox
{
    /// <summary>שומר את המייל בתור במצב Pending.</summary>
    public Task EnqueueAsync(string to, string template, IReadOnlyDictionary<string, string> data, CancellationToken ct)
    {
        return repository.EnqueueAsync(to, template, JsonSerializer.Serialize(data), ct);
    }
}
