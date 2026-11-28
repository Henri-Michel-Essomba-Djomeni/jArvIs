using System.Threading.Channels;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Core.Bus;

/// <summary>
/// Canaux internes du pipeline. Un canal n'a qu'un seul lecteur : la diffusion à plusieurs
/// détecteurs est faite par l'EventDispatcher (chapitre 9), pas par le canal.
/// </summary>
public sealed class EventBus : IEventPublisher
{
    private long _dropped;

    public long DroppedEvents => Interlocked.Read(ref _dropped);

    public Channel<SecurityEvent> Events { get; }
    public Channel<Finding> Findings { get; } = Channel.CreateUnbounded<Finding>();
    public Channel<Incident> Incidents { get; } = Channel.CreateUnbounded<Incident>();
    public Channel<DecisionResult> Decisions { get; } = Channel.CreateUnbounded<DecisionResult>();

    public EventBus()
    {
        // Si le système sature, on jette les plus anciens événements et on les compte.
        Events = Channel.CreateBounded<SecurityEvent>(
            new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropOldest },
            _ => Interlocked.Increment(ref _dropped));
    }

    public ValueTask PublishAsync(SecurityEvent securityEvent, CancellationToken ct = default)
        => Events.Writer.WriteAsync(securityEvent, ct);
}