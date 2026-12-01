#if DEBUG
using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;

namespace JArvIs.Service.Debug;

/// <summary>InjectEvent (administrateur, Debug seulement) : publie tel quel un SecurityEvent reçu en JSON dans l'EventBus.</summary>
public sealed class DebugIpcHandler : IIpcHandler
{
    private static readonly string[] Types = { "InjectEvent" };

    private readonly IEventPublisher _publisher;
    private readonly TimeProvider _time;

    public DebugIpcHandler(IEventPublisher publisher, TimeProvider time)
    {
        _publisher = publisher;
        _time = time;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => true;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        var received = IpcPayload.Require<SecurityEvent>(payload);

        // Un injecteur de test peut omettre l'identifiant, l'horodatage ou les données.
        var securityEvent = received with
        {
            Id = received.Id == Guid.Empty ? Guid.NewGuid() : received.Id,
            Timestamp = received.Timestamp == default ? _time.GetUtcNow() : received.Timestamp,
            Data = received.Data ?? new Dictionary<string, string>()
        };

        await _publisher.PublishAsync(securityEvent, ct);
        return new OkResponse(true);
    }
}
#endif