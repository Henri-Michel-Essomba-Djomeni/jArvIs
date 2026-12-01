using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;

namespace JArvIs.Core.Config;

/// <summary>Lit et écrit config/modules.json ; un code absent vaut « activé ». Relit le fichier s'il change.</summary>
public sealed class ModuleSwitch : IModuleSwitch
{
    private const long CheckIntervalMs = 2000;

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    /// <summary>Les douze modules, de D01 à D12.</summary>
    public static IReadOnlyList<string> Codes { get; } = Enumerable.Range(1, 12).Select(i => $"D{i:00}").ToArray();

    private readonly string _file;
    private readonly object _lock = new();
    private Dictionary<string, bool> _flags = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _loadedWriteTime = DateTime.MinValue;
    private long _lastCheck;
    private bool _checkedOnce;

    public ModuleSwitch(JArvIsPaths paths) => _file = Path.Combine(paths.Config, "modules.json");

    public bool IsEnabled(string moduleCode)
    {
        lock (_lock)
        {
            Refresh(force: false);
            return !_flags.TryGetValue(moduleCode, out var enabled) || enabled;
        }
    }

    public IReadOnlyList<(string Code, bool Enabled)> GetAll()
    {
        lock (_lock)
        {
            Refresh(force: false);
            return Codes.Select(code => (code, !_flags.TryGetValue(code, out var enabled) || enabled)).ToList();
        }
    }

    /// <summary>Active ou désactive un module et l'écrit dans modules.json. Code inconnu : ArgumentException.</summary>
    public void SetEnabled(string moduleCode, bool enabled)
    {
        var code = Codes.FirstOrDefault(c => string.Equals(c, moduleCode, StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException($"Module inconnu : {moduleCode}", nameof(moduleCode));

        lock (_lock)
        {
            Refresh(force: true);
            var updated = new Dictionary<string, bool>(_flags, StringComparer.OrdinalIgnoreCase) { [code] = enabled };

            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".tmp";
            var ordered = updated.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value);
            File.WriteAllText(temp, JsonSerializer.Serialize(ordered, WriteOptions));
            File.Move(temp, _file, overwrite: true);

            _flags = updated;
            _loadedWriteTime = File.GetLastWriteTimeUtc(_file);
            _lastCheck = Environment.TickCount64;
            _checkedOnce = true;
        }
    }

    private void Refresh(bool force)
    {
        var now = Environment.TickCount64;
        if (!force && _checkedOnce && now - _lastCheck < CheckIntervalMs) return;
        _lastCheck = now;
        _checkedOnce = true;

        if (!File.Exists(_file))
        {
            _flags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            _loadedWriteTime = DateTime.MinValue;
            return;
        }

        var writeTime = File.GetLastWriteTimeUtc(_file);
        if (writeTime == _loadedWriteTime) return;

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(_file))
                         ?? new Dictionary<string, bool>();
            _flags = new Dictionary<string, bool>(parsed, StringComparer.OrdinalIgnoreCase);
            _loadedWriteTime = writeTime;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Fichier illisible ou en cours d'écriture : on garde les réglages précédents.
        }
    }
}