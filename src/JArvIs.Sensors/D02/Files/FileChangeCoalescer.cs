namespace JArvIs.Sensors.D02.Files;

/// <summary>
/// Regroupe les rafales de "Changed" : plusieurs changements du même fichier en moins de 500 ms
/// ne donnent qu'un seul FileModified (chapitre 16.5).
/// </summary>
public sealed class FileChangeCoalescer
{
    private readonly TimeSpan _window;
    private readonly Func<DateTimeOffset> _clock;
    private readonly Dictionary<string, DateTimeOffset> _last = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public FileChangeCoalescer(TimeSpan? window = null, Func<DateTimeOffset>? clock = null)
    {
        _window = window ?? TimeSpan.FromMilliseconds(500);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Vrai si ce changement doit produire un événement.</summary>
    public bool ShouldPublish(string path)
    {
        lock (_lock)
        {
            var now = _clock();
            if (_last.TryGetValue(path, out var last) && now - last < _window)
                return false;

            _last[path] = now;
            if (_last.Count > 2000) Purge(now);
            return true;
        }
    }

    private void Purge(DateTimeOffset now)
    {
        foreach (var key in _last.Where(kv => now - kv.Value >= _window).Select(kv => kv.Key).ToList())
            _last.Remove(key);
    }
}
