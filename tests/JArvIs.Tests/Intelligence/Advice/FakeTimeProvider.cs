namespace JArvIs.Tests.Intelligence.Advice;

internal sealed class FakeTimeProvider : TimeProvider
{
    private readonly object _lock = new();
    private readonly List<FakeTimer> _timers = new();
    private DateTimeOffset _utcNow;
    private TimeZoneInfo _localZone;

    public FakeTimeProvider(DateTimeOffset? initialUtc = null, TimeZoneInfo? localTimeZone = null)
    {
        _utcNow = (initialUtc ?? new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)).ToUniversalTime();
        _localZone = localTimeZone ?? TimeZoneInfo.Utc;
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _utcNow;
        }
    }

    public override TimeZoneInfo LocalTimeZone => _localZone;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new FakeTimer(this, callback, state);
        timer.Change(dueTime, period);
        lock (_lock)
        {
            _timers.Add(timer);
        }
        return timer;
    }

    public void Advance(TimeSpan delta)
    {
        List<(TimerCallback Callback, object? State)>? dueCallbacks = null;

        lock (_lock)
        {
            _utcNow = _utcNow.Add(delta);

            foreach (var timer in _timers)
            {
                if (timer.TryAdvance(_utcNow, out var callback, out var state))
                {
                    dueCallbacks ??= new List<(TimerCallback, object?)>();
                    dueCallbacks.Add((callback, state));
                }
            }
        }

        if (dueCallbacks is null)
            return;

        foreach (var (callback, state) in dueCallbacks)
            callback(state);
    }

    public void SetUtcNow(DateTimeOffset utcNow)
    {
        lock (_lock)
        {
            _utcNow = utcNow.ToUniversalTime();
        }
    }

    public void SetLocalTimeZone(TimeZoneInfo zone) => _localZone = zone;

    private void RemoveTimer(FakeTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class FakeTimer : ITimer
    {
        private readonly FakeTimeProvider _owner;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private DateTimeOffset? _nextDueUtc;
        private TimeSpan _period = Timeout.InfiniteTimeSpan;
        private bool _disposed;

        public FakeTimer(FakeTimeProvider owner, TimerCallback callback, object? state)
        {
            _owner = owner;
            _callback = callback;
            _state = state;
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_owner._lock)
            {
                if (_disposed)
                    return false;

                _period = period;
                _nextDueUtc = dueTime == Timeout.InfiniteTimeSpan
                    ? null
                    : _owner._utcNow.Add(dueTime);
                return true;
            }
        }

        public bool TryAdvance(DateTimeOffset nowUtc, out TimerCallback callback, out object? state)
        {
            if (!_disposed && _nextDueUtc is { } due && nowUtc >= due)
            {
                if (_period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero)
                {
                    _nextDueUtc = null;
                }
                else
                {
                    var next = due.Add(_period);
                    while (next <= nowUtc)
                        next = next.Add(_period);
                    _nextDueUtc = next;
                }
                callback = _callback;
                state = _state;
                return true;
            }

            callback = null!;
            state = null;
            return false;
        }

        public void Dispose()
        {
            lock (_owner._lock)
            {
                _disposed = true;
                _nextDueUtc = null;
            }
            _owner.RemoveTimer(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
