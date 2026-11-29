namespace JArvIs.Core.Storage;

public interface ICacheRepository
{
    /// <summary>
    /// SHA-256 mémorisé pour ce fichier, ou null si le chemin, la taille ou la date de modification ont changé.
    /// Le chemin est comparé sans tenir compte de la casse. mtimeUtc accepte File.GetLastWriteTimeUtc(path).
    /// La table intel_cache est gérée par D09 (SqliteIntelCache), pas ici.
    /// </summary>
    Task<string?> GetHashAsync(string path, long size, DateTimeOffset mtimeUtc, CancellationToken ct);

    /// <summary>Mémorise le hash ; remplace toute ancienne version du même chemin.</summary>
    Task SetHashAsync(string path, long size, DateTimeOffset mtimeUtc, string sha256, CancellationToken ct);
}