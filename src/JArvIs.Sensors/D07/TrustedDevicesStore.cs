using System.Text.Json;

namespace JArvIs.Sensors.D07;

/// <summary>Numéros de série des supports de confiance (config/trusted-devices.json).</summary>
public interface ITrustedDevices
{
    /// <summary>Vrai si le numéro de série figure dans la liste. Absent, vide ou liste illisible : faux.</summary>
    bool Contains(string? serialNumber);
}

public sealed class TrustedDevicesStore : ITrustedDevices
{
    private readonly string _path;
    private readonly object _lock = new();
    private HashSet<string>? _serials;
    private DateTime _stamp;

    public TrustedDevicesStore(string path) => _path = path;

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "jArvIs", "config", "trusted-devices.json");

    public bool Contains(string? serialNumber)
    {
        if (string.IsNullOrWhiteSpace(serialNumber)) return false;
        lock (_lock)
        {
            try
            {
                if (!File.Exists(_path)) return false;
                var stamp = File.GetLastWriteTimeUtc(_path);
                if (_serials is null || stamp != _stamp)
                {
                    var loaded = JsonSerializer.Deserialize<string[]>(File.ReadAllText(_path));
                    _serials = new HashSet<string>(loaded ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                    _stamp = stamp;
                }
                return _serials.Contains(serialNumber.Trim());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return false;   // liste illisible : le support est traité comme inconnu (finding Low, sans danger)
            }
        }
    }
}
