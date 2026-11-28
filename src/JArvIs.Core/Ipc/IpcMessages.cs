using System.Text.Json;

namespace JArvIs.Core.Ipc;

/// <summary>Requête de l'interface : une ligne JSON par message.</summary>
public sealed record IpcRequest(string Type, string? Id, JsonElement Payload);

/// <summary>Réponse du service : même Id que la requête ; en cas d'échec, Error porte un code.</summary>
public sealed record IpcResponse(string? Id, string? Type, object? Payload, string? Error)
{
    public static IpcResponse Failure(string? id, string error) => new(id, null, null, error);
}

/// <summary>Notification poussée par le service, sans Id.</summary>
public sealed record IpcNotification(string Type, object? Payload);

/// <summary>Réponse de GetStatus (Annexe F).</summary>
public sealed record StatusInfo(string Version, DateTimeOffset StartedAt, long EventsProcessed, long DroppedEvents);