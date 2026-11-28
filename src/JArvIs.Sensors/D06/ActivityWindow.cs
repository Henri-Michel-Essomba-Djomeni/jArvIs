namespace JArvIs.Sensors.D06;

/// <summary>Fenêtre glissante des modifications de fichiers (chapitre 20.2). Pas thread-safe : le détecteur la protège.</summary>
public sealed class ActivityWindow
{
    private sealed record Entry(DateTimeOffset At, string Path, string? OldPath);

    private readonly TimeSpan _span;
    private readonly List<Entry> _entries = new();

    public ActivityWindow(TimeSpan? span = null) => _span = span ?? TimeSpan.FromSeconds(10);

    public TimeSpan Span => _span;
    public int Count => _entries.Count;

    /// <summary>oldPath = null : modification ; oldPath renseigné (même vide) : renommage.</summary>
    public void Add(DateTimeOffset at, string path, string? oldPath = null)
    {
        _entries.Add(new Entry(at, path, oldPath));
        Prune(at);
    }

    public void Prune(DateTimeOffset now) => _entries.RemoveAll(e => now - e.At > _span);

    public int DistinctFolders =>
        _entries.Select(e => System.IO.Path.GetDirectoryName(e.Path) ?? "")
                .Distinct(StringComparer.OrdinalIgnoreCase).Count();

    /// <summary>Nombre de renommages, extension d'arrivée la plus fréquente, et sa part (0 à 1).</summary>
    public (int Renames, string Extension, double Share) DominantRenameExtension()
    {
        var renames = _entries.Where(e => e.OldPath is not null).ToList();
        if (renames.Count == 0) return (0, "", 0);

        var top = renames
            .GroupBy(e => System.IO.Path.GetExtension(e.Path).ToLowerInvariant())
            .OrderByDescending(g => g.Count())
            .First();
        return (renames.Count, top.Key, (double)top.Count() / renames.Count);
    }

    /// <summary>Les derniers fichiers distincts touchés, du plus récent au plus ancien.
    /// Un fichier renommé est compté sous son nouveau nom (l'ancien n'existe plus).</summary>
    public IReadOnlyList<string> RecentPaths(int max)
    {
        var renamedAway = new HashSet<string>(
            _entries.Where(e => !string.IsNullOrEmpty(e.OldPath)).Select(e => e.OldPath!),
            StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        for (int i = _entries.Count - 1; i >= 0 && result.Count < max; i--)
        {
            string p = _entries[i].Path;
            if (renamedAway.Contains(p) || !seen.Add(p)) continue;
            result.Add(p);
        }
        return result;
    }
}
