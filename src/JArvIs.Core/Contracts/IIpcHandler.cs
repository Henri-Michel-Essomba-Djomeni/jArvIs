using System.Text.Json;

namespace JArvIs.Core.Contracts;

public interface IIpcHandler
{
    IReadOnlyCollection<string> MessageTypes { get; }   // ex. { "CheckUrl" }
    bool RequiresAdmin(string messageType);
    Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct);
}