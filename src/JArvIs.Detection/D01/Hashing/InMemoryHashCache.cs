using System.Collections.Concurrent;

namespace JArvIs.Detection.D01.Hashing;

/// <summary>Implémentation en mémoire de <see cref="IHashCache"/>.</summary>
public sealed class InMemoryHashCache : IHashCache
{
    private readonly ConcurrentDictionary<(string Path, long Size, DateTime LastWriteUtc), string> _cache =
        new(CacheKeyComparer.Instance);

    public string? TryGet(string filePath, long size, DateTime lastWriteUtc)
        => _cache.TryGetValue((filePath, size, lastWriteUtc), out var hash) ? hash : null;

    public void Set(string filePath, long size, DateTime lastWriteUtc, string hash)
        => _cache[(filePath, size, lastWriteUtc)] = hash;

    private sealed class CacheKeyComparer : IEqualityComparer<(string Path, long Size, DateTime LastWriteUtc)>
    {
        public static readonly CacheKeyComparer Instance = new();

        public bool Equals((string Path, long Size, DateTime LastWriteUtc) x, (string Path, long Size, DateTime LastWriteUtc) y)
            => x.Size == y.Size
               && x.LastWriteUtc == y.LastWriteUtc
               && string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Path, long Size, DateTime LastWriteUtc) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path),
                obj.Size,
                obj.LastWriteUtc);
    }
}
