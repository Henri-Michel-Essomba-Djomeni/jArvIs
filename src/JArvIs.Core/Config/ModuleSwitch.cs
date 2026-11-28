using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Paths;

namespace JArvIs.Core.Config;

/// <summary>Lit config/modules.json ; un code absent vaut « activé ». Relit le fichier s'il change.</summary>
public sealed class ModuleSwitch : IModuleSwitch
{
    private const long CheckIntervalMs = 2000;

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
            Refresh();
            return !_flags.TryGetValue(moduleCode, out var enabled) || enabled;
        }
    }

    private void Refresh()
    {
        var now = Environment.TickCount64;
        if (_checkedOnce && now - _lastCheck < CheckIntervalMs) return;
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