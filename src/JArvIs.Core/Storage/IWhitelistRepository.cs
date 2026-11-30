namespace JArvIs.Core.Storage;

public interface IWhitelistRepository
{
    /// <summary>Ajoute un hash (sans effet s'il est déjà présent). Lève ArgumentException si le SHA-256 est invalide.</summary>
    Task AddAsync(string sha256, string reason, CancellationToken ct);

    /// <summary>Chargement en lot (known_good_hashes.txt au démarrage) : tout ou rien, une seule transaction.</summary>
    Task AddRangeAsync(IEnumerable<(string Sha256, string Reason)> items, CancellationToken ct);

    Task<bool> ContainsAsync(string sha256, CancellationToken ct);
}