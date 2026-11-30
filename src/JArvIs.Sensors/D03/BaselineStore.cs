using System.Text.Json;

namespace JArvIs.Sensors.D03;

/// <summary>Ports connus (config/baseline-ports.json). Seul un administrateur modifie ce fichier ensuite.</summary>
public interface IBaselinePorts
{
    /// <summary>Vrai si le port est connu. Baseline absente ou illisible : vrai (on ne déclare rien de nouveau).</summary>
    bool Contains(int port);
}

public sealed class BaselineStore : IBaselinePorts
{
    private readonly string _path;
    private readonly object _lock = new();
    private HashSet<int>? _ports;
    private DateTime _stamp;

    public BaselineStore(string path) => _path = path;

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "jArvIs", "config", "baseline-ports.json");

    public bool Exists => File.Exists(_path);

    public void Save(IEnumerable<int> ports)
    {
        var sorted = ports.Distinct().OrderBy(p => p).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(sorted, new JsonSerializerOptions { WriteIndented = true }));
        lock (_lock) { _ports = null; }
    }

    public bool Contains(int port)
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(_path)) return true;
                var stamp = File.GetLastWriteTimeUtc(_path);
                if (_ports is null || stamp != _stamp)
                {
                    var loaded = JsonSerializer.Deserialize<int[]>(File.ReadAllText(_path));
                    _ports = new HashSet<int>(loaded ?? Array.Empty<int>());
                    _stamp = stamp;
                }
                return _ports.Contains(port);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return true;   // baseline illisible : pas de fausse alerte
            }
        }
    }
}
