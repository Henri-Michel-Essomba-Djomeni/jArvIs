namespace JArvIs.Detection.D01.Hashing;

/// <summary>Cache de hash par clé (chemin, taille, date de modification UTC).</summary>
public interface IHashCache
{
    /// <summary>Tente d'obtenir un hash mis en cache. Retourne <c>null</c> si absent.</summary>
    string? TryGet(string filePath, long size, DateTime lastWriteUtc);

    /// <summary>Stocke un hash en cache.</summary>
    void Set(string filePath, long size, DateTime lastWriteUtc, string hash);
}
