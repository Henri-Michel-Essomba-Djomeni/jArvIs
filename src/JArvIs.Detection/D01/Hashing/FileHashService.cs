using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Hashing;

/// <summary>Calcule le SHA-256 d'un fichier avec cache et tolérance aux accès refusés.</summary>
public sealed class FileHashService
{
    private const int MaxRetries = 3;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly IHashCache _cache;
    private readonly ILogger<FileHashService> _logger;

    public FileHashService(IHashCache cache, ILogger<FileHashService> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    /// <summary>
    /// Retourne le SHA-256 en hexadécimal minuscule du fichier, ou <c>null</c> si
    /// le fichier est introuvable ou si l'accès est définitivement refusé après 3 tentatives.
    /// </summary>
    public async Task<string?> ComputeHashAsync(string filePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            _logger.LogWarning(ex, "Chemin invalide pour le calcul du hash : {Chemin}.", filePath);
            return null;
        }

        var info = new FileInfo(fullPath);
        if (!info.Exists)
            return null;

        var size = info.Length;
        var lastWriteUtc = info.LastWriteTimeUtc;

        var cached = _cache.TryGet(fullPath, size, lastWriteUtc);
        if (cached is not null)
            return cached;

        for (var attempt = 0; attempt <= MaxRetries; attempt++)
        {
            try
            {
                await using var stream = new FileStream(
                    fullPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete,
                    bufferSize: 81920,
                    useAsync: true);

                var hashBytes = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
                var hex = Convert.ToHexStringLower(hashBytes);

                // Revalider les métadonnées après la lecture pour éviter de mettre en cache un état incohérent
                info.Refresh();
                if (info.Exists && info.Length == size && info.LastWriteTimeUtc == lastWriteUtc)
                    _cache.Set(fullPath, size, lastWriteUtc, hex);

                return hex;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                _logger.LogDebug("Fichier disparu pendant le calcul du hash : {Chemin}.", fullPath);
                return null;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                if (attempt < MaxRetries)
                {
                    _logger.LogWarning(
                        "Accès refusé à {Chemin}, nouvel essai {Tentative}/{Max}.",
                        fullPath, attempt + 1, MaxRetries);
                    await Task.Delay(RetryDelay, ct).ConfigureAwait(false);
                }
                else
                {
                    _logger.LogError(
                        "Accès refusé définitivement à {Chemin} après {Max} tentatives.",
                        fullPath, MaxRetries);
                    return null;
                }
            }
        }

        return null;
    }
}
