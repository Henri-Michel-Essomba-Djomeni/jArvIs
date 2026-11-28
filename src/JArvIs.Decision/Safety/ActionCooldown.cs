using System.Collections.Concurrent;
using JArvIs.Core.Models;

namespace JArvIs.Decision.Safety;

/// <summary>
/// Empêche de répéter la même action sur la même cible pendant 10 minutes (10.6).
/// Le moteur de décision consulte ; le moteur de réponse enregistre après exécution.
/// </summary>
public sealed class ActionCooldown
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _last = new();
    private readonly TimeProvider _time;
    private readonly TimeSpan _window;

    public ActionCooldown(TimeProvider? time = null, TimeSpan? window = null)
    {
        _time = time ?? TimeProvider.System;
        _window = window ?? TimeSpan.FromMinutes(10);
    }

    public bool IsActive(ActionKind kind, string target) =>
        _last.TryGetValue(Key(kind, target), out var at) && _time.GetUtcNow() - at < _window;

    public void Record(ActionKind kind, string target)
    {
        var now = _time.GetUtcNow();
        _last[Key(kind, target)] = now;

        if (_last.Count > 1000)
            foreach (var pair in _last.Where(p => now - p.Value >= _window))
                _last.TryRemove(pair.Key, out _);
    }

    // « pid:42;start:... » et « pid:42 » désignent la même cible.
    private static string Key(ActionKind kind, string target) =>
        $"{kind}|{target.Split(';')[0].Trim().ToLowerInvariant()}";
}