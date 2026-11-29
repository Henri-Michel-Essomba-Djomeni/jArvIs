using System.Net;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D09;

/// <summary>Charge et surveille la liste noire d'adresses IP (rules/intel/bad-ips.txt).</summary>
public sealed class IntelLists
{
    private readonly string _filePath;
    private readonly ILogger<IntelLists> _logger;
    private readonly object _lock = new();
    private HashSet<IPAddress> _badIps = new();
    private DateTime _lastModifiedUtc;
    private long _lastLength = -1;

    public IntelLists(JArvIsPaths paths, ILogger<IntelLists> logger)
    {
        _filePath = Path.Combine(paths.Rules, "intel", "bad-ips.txt");
        _logger = logger;
        Reload();
    }

    /// <summary>Vérifie si l'adresse IP est dans la liste noire locale.</summary>
    public bool Contains(IPAddress address)
    {
        RefreshIfChanged();
        var normalized = NormalizeIp(address);
        lock (_lock)
        {
            return _badIps.Contains(normalized);
        }
    }

    /// <summary>Vérifie si l'adresse IP texte est dans la liste noire locale.</summary>
    public bool Contains(string? address) =>
        IPAddress.TryParse(address?.Trim(), out var ip) && Contains(ip);

    private void RefreshIfChanged()
    {
        try
        {
            var info = new FileInfo(_filePath);
            if (!info.Exists)
            {
                lock (_lock)
                {
                    if (_badIps.Count > 0)
                    {
                        _badIps = new HashSet<IPAddress>();
                        _lastModifiedUtc = default;
                        _lastLength = -1;
                    }
                }
                return;
            }

            if (info.LastWriteTimeUtc == _lastModifiedUtc && info.Length == _lastLength)
                return;

            Reload();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D09 : impossible de vérifier {Fichier}.", _filePath);
        }
    }

    private void Reload()
    {
        try
        {
            var info = new FileInfo(_filePath);
            if (!info.Exists)
            {
                _logger.LogInformation("D09 : fichier {Fichier} absent, liste noire vide.", _filePath);
                lock (_lock)
                {
                    _badIps = new HashSet<IPAddress>();
                    _lastModifiedUtc = default;
                    _lastLength = -1;
                }
                return;
            }

            var lines = File.ReadAllLines(_filePath);
            var set = new HashSet<IPAddress>();

            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
                    continue;

                if (IPAddress.TryParse(trimmed, out var ip))
                    set.Add(NormalizeIp(ip));
                else
                    _logger.LogWarning("D09 : adresse IP invalide ignorée dans bad-ips.txt : {Ligne}.", trimmed);
            }

            info.Refresh();
            lock (_lock)
            {
                _badIps = set;
                _lastModifiedUtc = info.LastWriteTimeUtc;
                _lastLength = info.Length;
            }

            _logger.LogInformation("D09 : {Nombre} adresses IP chargées depuis {Fichier}.", set.Count, _filePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D09 : impossible de charger {Fichier}.", _filePath);
        }
    }

    private static IPAddress NormalizeIp(IPAddress address) =>
        address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
