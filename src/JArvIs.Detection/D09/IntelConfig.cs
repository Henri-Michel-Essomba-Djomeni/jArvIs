using System.Text.Json;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D09;

/// <summary>Configuration du module D09 — chargée depuis config/intel.json.</summary>
public sealed class IntelConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public bool VirusTotalEnabled { get; init; } = true;
    public int RequestsPerMinute { get; init; } = 4;
    public int RequestsPerDay { get; init; } = 500;

    /// <summary>Charge la configuration depuis config/intel.json ou retourne les valeurs par défaut.</summary>
    public static IntelConfig Load(JArvIsPaths paths, ILogger logger)
    {
        var filePath = Path.Combine(paths.Config, "intel.json");
        try
        {
            if (File.Exists(filePath))
            {
                var json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<IntelConfig>(json, JsonOptions) ?? new IntelConfig();
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "D09 : impossible de lire {Fichier}, utilisation des valeurs par défaut.", filePath);
        }
        return new IntelConfig();
    }
}
