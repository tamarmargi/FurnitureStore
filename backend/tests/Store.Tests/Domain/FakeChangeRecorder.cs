using Store.BL.Dtos.Products;
using Store.BL.Services.ChangeLog;

namespace Store.Tests.Domain;

/// <summary>Change recorder for unit tests: keeps what was recorded instead of writing to the database.</summary>
public sealed class FakeChangeRecorder : IChangeRecorder
{
    public List<(string Type, int Id, string? Name, string Action, IReadOnlyList<ProductChangeDto> Changes)> Recorded { get; } = [];

    /// <summary>שומר את הרשומה בזיכרון.</summary>
    public void Record(string entityType, int entityId, string? entityName, string action, IReadOnlyList<ProductChangeDto> changes) =>
        Recorded.Add((entityType, entityId, entityName, action, changes));

    /// <summary>אין מה לשמור.</summary>
    public Task SaveAsync(CancellationToken ct) => Task.CompletedTask;
}
