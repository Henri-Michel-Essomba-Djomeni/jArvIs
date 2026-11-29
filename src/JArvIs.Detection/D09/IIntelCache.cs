namespace JArvIs.Detection.D09;

/// <summary>Cache local des verdicts de réputation (table intel_cache).</summary>
public interface IIntelCache
{
    /// <summary>Cherche un verdict en cache. Retourne null si absent ou expiré.</summary>
    Task<IntelResult?> TryGetAsync(string kind, string indicator, CancellationToken ct);

    /// <summary>Insère ou met à jour un verdict en cache.</summary>
    Task SetAsync(string kind, string indicator, IntelResult result, CancellationToken ct);
}
