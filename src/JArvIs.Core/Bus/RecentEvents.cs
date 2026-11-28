using System.Collections.Concurrent;
using JArvIs.Core.Models;

namespace JArvIs.Core.Bus;

/// <summary>
/// Garde les derniers événements (50 000 par défaut) pour retrouver ceux qui sont derrière un Finding.
/// Dictionnaire concurrent + file d'ordre d'arrivée pour éliminer les plus anciens.
/// </summary>
public sealed class RecentEvents
{
    private readonly ConcurrentDictionary<Guid, SecurityEvent> _byId = new();
    private readonly ConcurrentQueue<Guid> _order = new();
    private readonly int _capacity;

    public RecentEvents(int capacity = 50_000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
    }

    public int Count => _byId.Count;

    public void Add(SecurityEvent securityEvent)
    {
        // Même Id déjà connu : on remplace la valeur sans doubler l'entrée dans la file.
        if (!_byId.TryAdd(securityEvent.Id, securityEvent))
        {
            _byId[securityEvent.Id] = securityEvent;
            return;
        }

        _order.Enqueue(securityEvent.Id);
        while (_byId.Count > _capacity && _order.TryDequeue(out var oldest))
            _byId.TryRemove(oldest, out _);
    }

    public bool TryGet(Guid id, out SecurityEvent securityEvent)
    {
        var found = _byId.TryGetValue(id, out var value);
        securityEvent = value!;
        return found;
    }

    /// <summary>Retourne les événements trouvés, dans l'ordre demandé ; les Id inconnus sont ignorés.</summary>
    public IReadOnlyList<SecurityEvent> GetMany(IEnumerable<Guid> ids)
    {
        var result = new List<SecurityEvent>();
        foreach (var id in ids)
            if (_byId.TryGetValue(id, out var e)) result.Add(e);
        return result;
    }
}