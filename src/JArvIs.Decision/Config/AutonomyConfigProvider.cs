using System.Text.Json;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Decision.Config;

/// <summary>Lit config/autonomy.json (créé avec les valeurs par défaut si absent) et le relit s'il change.</summary>
public sealed class AutonomyConfigProvider
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed record AutonomyFile(int? ObserveBelow, int? AutoActFrom, bool? AllowAutoActions);

    private readonly string _file;
    private readonly ILogger<AutonomyConfigProvider> _logger;
    private readonly object _lock = new();
    private AutonomyConfig _current = new();
    private DateTime _loadedWriteTime = DateTime.MinValue;
    private bool _creationFailed;

    public AutonomyConfigProvider(JArvIsPaths paths, ILogger<AutonomyConfigProvider> logger)
    {
        _file = Path.Combine(paths.Config, "autonomy.json");
        _logger = logger;
    }

    public AutonomyConfig Get()
    {
        lock (_lock)
        {
            if (!File.Exists(_file)) CreateDefaultFile();
            if (!File.Exists(_file)) return _current;

            var writeTime = File.GetLastWriteTimeUtc(_file);
            if (writeTime != _loadedWriteTime)
            {
                _current = Load();
                _loadedWriteTime = writeTime;
            }
            return _current;
        }
    }

    private AutonomyConfig Load()
    {
        var defaults = new AutonomyConfig();
        try
        {
            var file = JsonSerializer.Deserialize<AutonomyFile>(File.ReadAllText(_file), Json);
            var config = new AutonomyConfig(
                file?.ObserveBelow ?? defaults.ObserveBelow,
                file?.AutoActFrom ?? defaults.AutoActFrom,
                file?.AllowAutoActions ?? defaults.AllowAutoActions);

            // Validation du 10.7 : 0 < observeBelow < autoActFrom <= 100.
            if (config.ObserveBelow > 0 && config.ObserveBelow < config.AutoActFrom && config.AutoActFrom <= 100)
                return config;

            _logger.LogError("autonomy.json invalide (observeBelow={Observe}, autoActFrom={Auto}) : valeurs par défaut utilisées",
                config.ObserveBelow, config.AutoActFrom);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "autonomy.json illisible : valeurs par défaut utilisées");
        }
        return defaults;
    }

    private void CreateDefaultFile()
    {
        var defaults = new AutonomyConfig();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file, JsonSerializer.Serialize(
                new AutonomyFile(defaults.ObserveBelow, defaults.AutoActFrom, defaults.AllowAutoActions), Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (_creationFailed) return;
            _creationFailed = true;
            _logger.LogWarning(ex, "Impossible de créer autonomy.json : valeurs par défaut utilisées");
        }
    }

    /// <summary>Valide puis écrit autonomy.json. Valeurs invalides : ArgumentException.</summary>
    public void Save(AutonomyConfig config)
    {
        if (!(config.ObserveBelow > 0 && config.ObserveBelow < config.AutoActFrom && config.AutoActFrom <= 100))
            throw new ArgumentException("Valeurs invalides : 0 < observeBelow < autoActFrom <= 100.", nameof(config));

        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(
                new AutonomyFile(config.ObserveBelow, config.AutoActFrom, config.AllowAutoActions), Json));
            File.Move(temp, _file, overwrite: true);

            _current = config;
            _loadedWriteTime = File.GetLastWriteTimeUtc(_file);
        }
    }

}