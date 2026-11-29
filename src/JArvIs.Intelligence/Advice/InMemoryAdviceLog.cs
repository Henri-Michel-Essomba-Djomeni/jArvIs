namespace JArvIs.Intelligence.Advice;

/// <summary>Implémentation en mémoire de IAdviceLog (repli tant que la migration SQLite 002_advice.sql n'existe pas).</summary>
public sealed class InMemoryAdviceLog : IAdviceLog
{
    private readonly object _lock = new();
    private readonly Dictionary<string, AdviceLogEntry> _latestById = new(StringComparer.Ordinal);
    private readonly List<AdviceLogEntry> _history = new();

    public Task RecordAsync(string adviceId, DateTimeOffset timestampUtc, AdviceStatus status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var entry = new AdviceLogEntry(adviceId, timestampUtc.ToUniversalTime(), status);
        lock (_lock)
        {
            _latestById[adviceId] = entry;
            _history.Add(entry);
        }

        return Task.CompletedTask;
    }

    public Task<AdviceLogEntry?> GetLatestAsync(string adviceId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        lock (_lock)
        {
            return Task.FromResult(_latestById.TryGetValue(adviceId, out var entry) ? entry : null);
        }
    }

    /// <summary>Retourne une copie chronologique de l'historique (utile pour les vérifications et tests).</summary>
    public IReadOnlyList<AdviceLogEntry> GetHistorySnapshot()
    {
        lock (_lock)
        {
            return _history.ToList();
        }
    }
}
