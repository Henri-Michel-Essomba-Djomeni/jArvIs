namespace JArvIs.Intelligence.Correlation;

/// <summary>
/// Arbre des processus partagé (singleton) entre le feeder et le corrélateur.
/// Plusieurs threads l'utilisent : tout accès passe par le verrou.
/// </summary>
public sealed class ProcessTree
{
    public const int MaxDepth = 32;
    public const int MaxNodes = 20_000;
    public static readonly TimeSpan ExitedRetention = TimeSpan.FromMinutes(10);

    private readonly object _lock = new();
    private readonly Dictionary<int, ProcessNode> _nodes = new();
    private readonly Dictionary<int, DateTimeOffset> _exitedAt = new();
    private readonly TimeProvider _clock;

    public ProcessTree(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;

    public int Count
    {
        get { lock (_lock) return _nodes.Count; }
    }

    public ProcessNode? Get(int pid)
    {
        lock (_lock) return _nodes.GetValueOrDefault(pid);
    }

    public void OnProcessStarted(int pid, int parentPid, DateTimeOffset startTimeUtc, string? path)
    {
        lock (_lock)
        {
            // PID réutilisé : le nouveau processus remplace l'ancien.
            _nodes[pid] = new ProcessNode(pid, parentPid, startTimeUtc, path);
            _exitedAt.Remove(pid);
            Purge();
        }
    }

    public void OnProcessExited(int pid)
    {
        lock (_lock)
        {
            // On garde le nœud 10 minutes : la corrélation arrive souvent après la fin du processus.
            if (_nodes.ContainsKey(pid)) _exitedAt[pid] = _clock.GetUtcNow();
            Purge();
        }
    }

    /// <summary>Vrai si pid descend de ancestorPid (32 niveaux au maximum).</summary>
    public bool IsDescendant(int pid, int ancestorPid)
    {
        lock (_lock)
        {
            Purge();
            if (!_nodes.TryGetValue(pid, out var current)) return false;

            for (var level = 0; level < MaxDepth; level++)
            {
                // Parent inconnu : on s'arrête.
                if (!_nodes.TryGetValue(current.ParentPid, out var parent)) return false;

                // Garde anti-réutilisation de PID : un parent doit avoir démarré avant son enfant.
                if (parent.StartTimeUtc >= current.StartTimeUtc) return false;

                if (parent.Pid == ancestorPid) return true;
                current = parent;
            }

            return false;
        }
    }

    // À appeler seulement sous le verrou.
    private void Purge()
    {
        var now = _clock.GetUtcNow();

        List<int>? expired = null;
        foreach (var (pid, exitedAt) in _exitedAt)
            if (now - exitedAt > ExitedRetention)
                (expired ??= new List<int>()).Add(pid);

        if (expired is not null)
            foreach (var pid in expired) Remove(pid);

        // Plafond : on supprime les nœuds les plus anciens.
        if (_nodes.Count > MaxNodes)
        {
            var oldest = _nodes.Values
                .OrderBy(n => n.StartTimeUtc)
                .Take(_nodes.Count - MaxNodes)
                .Select(n => n.Pid)
                .ToList();
            foreach (var pid in oldest) Remove(pid);
        }
    }

    private void Remove(int pid)
    {
        _nodes.Remove(pid);
        _exitedAt.Remove(pid);
    }
}
