using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Trust;

/// <summary>
/// Liste blanche chargée depuis <c>rules/known_good_hashes.txt</c>.
/// Format : <c>sha256;nom</c> — les lignes vides et celles commençant par # sont ignorées.
/// </summary>
public sealed class InMemoryWhitelist : IWhitelist
{
    private readonly Dictionary<string, string> _hashes;

    public InMemoryWhitelist(JArvIsPaths paths, ILogger<InMemoryWhitelist> logger)
    {
        var filePath = Path.Combine(paths.Rules, "known_good_hashes.txt");
        try
        {
            _hashes = HashListLoader.Load(filePath, logger, "de liste blanche");
            logger.LogInformation("{Count} hash(s) chargé(s) dans la liste blanche.", _hashes.Count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Impossible de charger la liste blanche depuis {Chemin}.", filePath);
            _hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public bool Contains(string sha256)
        => !string.IsNullOrWhiteSpace(sha256) && _hashes.ContainsKey(sha256.Trim());
}
