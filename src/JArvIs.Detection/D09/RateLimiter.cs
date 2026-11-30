namespace JArvIs.Detection.D09;

/// <summary>Limiteur de débit à fenêtre glissante pour les appels API.</summary>
public sealed class RateLimiter
{
    private readonly int _maxPerMinute;
    private readonly int _maxPerDay;
    private readonly TimeProvider _timeProvider;
    private readonly object _lock = new();
    private readonly Queue<DateTimeOffset> _minuteWindow = new();
    private readonly Queue<DateTimeOffset> _dayWindow = new();

    public RateLimiter(int maxPerMinute, int maxPerDay, TimeProvider? timeProvider = null)
    {
        _maxPerMinute = maxPerMinute;
        _maxPerDay = maxPerDay;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Essaie d'acquérir un jeton. Retourne true si le quota le permet.</summary>
    public bool TryAcquire()
    {
        if (_maxPerMinute <= 0 || _maxPerDay <= 0)
            return false;

        lock (_lock)
        {
            var now = _timeProvider.GetUtcNow().ToUniversalTime();
            Purge(_minuteWindow, now, TimeSpan.FromMinutes(1));
            Purge(_dayWindow, now, TimeSpan.FromDays(1));

            if (_minuteWindow.Count >= _maxPerMinute || _dayWindow.Count >= _maxPerDay)
                return false;

            _minuteWindow.Enqueue(now);
            _dayWindow.Enqueue(now);
            return true;
        }
    }

    private static void Purge(Queue<DateTimeOffset> queue, DateTimeOffset now, TimeSpan window)
    {
        while (queue.Count > 0 && now - queue.Peek() >= window)
            queue.Dequeue();
    }
}
