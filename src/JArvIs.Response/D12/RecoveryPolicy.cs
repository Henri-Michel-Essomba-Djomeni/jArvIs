using System.Text.Json;

namespace JArvIs.Response.D12;

/// <summary>Réglages de config/recovery.json. Les valeurs hors limites sont ramenées dans des bornes sûres.</summary>
public sealed record RecoveryPolicy(
    int PinMinLength = 8,
    int MaxAttempts = 3,
    int LockoutMinutes = 15,
    int TotpToleranceSteps = 1,
    bool ForceChangeAtLogon = true)
{
    public static RecoveryPolicy Default { get; } = new();

    /// <summary>Un fichier absent ou illisible donne la politique par défaut (la plus sûre).</summary>
    public static RecoveryPolicy Load(string? path)
    {
        try
        {
            if (path is null || !File.Exists(path)) return Default;
            var policy = JsonSerializer.Deserialize<RecoveryPolicy>(
                File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return policy?.Normalized() ?? Default;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return Default;
        }
    }

    /// <summary>Lit le fichier ; s'il n'existe pas, l'écrit avec les valeurs par défaut (annexe B). Une erreur d'écriture est ignorée.</summary>
    public static RecoveryPolicy LoadOrCreate(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(
                    Default, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Pas grave : Load renverra la politique par défaut.
        }
        return Load(path);
    }

    /// <summary>PIN d'au moins 8 caractères, au moins un essai, au moins 1 minute, tolérance de 0 à 2 pas.</summary>
    public RecoveryPolicy Normalized() => this with
    {
        PinMinLength = Math.Max(8, PinMinLength),
        MaxAttempts = Math.Max(1, MaxAttempts),
        LockoutMinutes = Math.Max(1, LockoutMinutes),
        TotpToleranceSteps = Math.Clamp(TotpToleranceSteps, 0, 2)
    };
}