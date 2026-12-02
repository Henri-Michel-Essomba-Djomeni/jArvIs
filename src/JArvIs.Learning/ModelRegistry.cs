using System.Text.Json;

namespace JArvIs.Learning;

/// <summary>
/// Versions du modèle dans le dossier models : risk.v&lt;N&gt;.zip (+ .metrics.json), risk.zip (modèle actif),
/// risk.metrics.json (mesures du modèle actif) et metrics.history.jsonl (une ligne par entraînement).
/// </summary>
public sealed class ModelRegistry
{
    private static readonly JsonSerializerOptions Pretty = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web);

    public ModelRegistry(string root) => Root = root;

    public string Root { get; }
    public string ActiveModelPath => Path.Combine(Root, "risk.zip");
    public string ActiveMetricsPath => Path.Combine(Root, "risk.metrics.json");
    public string HistoryPath => Path.Combine(Root, "metrics.history.jsonl");

    public string VersionModelPath(int version) => Path.Combine(Root, $"risk.v{version}.zip");
    public string VersionMetricsPath(int version) => Path.Combine(Root, $"risk.v{version}.metrics.json");

    public int NextVersion()
    {
        if (!Directory.Exists(Root)) return 1;
        var max = 0;
        foreach (var file in Directory.GetFiles(Root, "risk.v*.zip"))
        {
            var name = Path.GetFileNameWithoutExtension(file)["risk.v".Length..];
            if (int.TryParse(name, out var n)) max = Math.Max(max, n);
        }
        return max + 1;
    }

    public TrainingReport? ReadActiveReport() =>
        File.Exists(ActiveMetricsPath)
            ? JsonSerializer.Deserialize<TrainingReport>(File.ReadAllText(ActiveMetricsPath), Compact)
            : null;

    public void SaveReport(TrainingReport report)
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(VersionMetricsPath(report.Version), JsonSerializer.Serialize(report, Pretty));
    }

    /// <summary>Rend la version active : copie son modèle et ses mesures vers risk.zip et risk.metrics.json.</summary>
    public void Activate(int version)
    {
        if (!File.Exists(VersionModelPath(version)))
            throw new FileNotFoundException($"La version {version} n'existe pas : {VersionModelPath(version)}");

        File.Copy(VersionModelPath(version), ActiveModelPath, overwrite: true);
        File.Copy(VersionMetricsPath(version), ActiveMetricsPath, overwrite: true);
    }

    public void AppendHistory(HistoryEntry entry)
    {
        Directory.CreateDirectory(Root);
        File.AppendAllText(HistoryPath, JsonSerializer.Serialize(entry, Compact) + Environment.NewLine);
    }

    public IReadOnlyList<HistoryEntry> ReadHistory()
    {
        if (!File.Exists(HistoryPath)) return Array.Empty<HistoryEntry>();
        return File.ReadLines(HistoryPath)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => JsonSerializer.Deserialize<HistoryEntry>(l, Compact)!)
            .ToList();
    }

    /// <summary>Retour à la dernière version acceptée avant la version active. Renvoie son numéro.</summary>
    public int Rollback()
    {
        var active = ReadActiveReport()?.Version
                     ?? throw new InvalidOperationException("Aucun modèle actif : rien à annuler.");

        var previous = ReadHistory().Where(h => h.Accepted && h.Version < active)
            .Select(h => h.Version).DefaultIfEmpty(-1).Max();
        if (previous < 0)
            throw new InvalidOperationException("Aucune version précédente acceptée : impossible de revenir en arrière.");

        Activate(previous);
        return previous;
    }
}
