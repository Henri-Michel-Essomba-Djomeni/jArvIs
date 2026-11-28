namespace JArvIs.Service;

/// <summary>Compteurs d'état du service, lus par GetStatus.</summary>
public sealed class ServiceStatus
{
    private long _eventsProcessed;

    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;

    public long EventsProcessed => Interlocked.Read(ref _eventsProcessed);

    public void EventProcessed() => Interlocked.Increment(ref _eventsProcessed);
}