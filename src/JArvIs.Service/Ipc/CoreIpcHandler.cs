using System.Text.Json;
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;

namespace JArvIs.Service.Ipc;

/// <summary>Gestionnaires du Pilier A. Jour 1 : GetStatus seulement ; les autres messages s'ajoutent ici.</summary>
public sealed class CoreIpcHandler : IIpcHandler
{
    private static readonly string[] Types = { "GetStatus" };

    private readonly EventBus _bus;
    private readonly ServiceStatus _status;

    public CoreIpcHandler(EventBus bus, ServiceStatus status)
    {
        _bus = bus;
        _status = status;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => false;

    public Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct) =>
        messageType switch
        {
            "GetStatus" => Task.FromResult<object?>(new StatusInfo(
                typeof(CoreIpcHandler).Assembly.GetName().Version?.ToString() ?? "0.0.0",
                _status.StartedAt, _status.EventsProcessed, _bus.DroppedEvents)),
            _ => throw new NotSupportedException($"Message non géré : {messageType}")
        };
}