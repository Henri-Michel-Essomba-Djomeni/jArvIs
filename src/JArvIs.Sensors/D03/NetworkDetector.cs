using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D03;

/// <summary>Règles D03-* du chapitre 17.4. D03 ne fait aucun appel à D09 (les IP dangereuses sont l'affaire de D09).</summary>
public sealed class NetworkDetector : IDetector
{
    private static readonly HashSet<int> CommonPorts = new() { 53, 80, 123, 443, 465, 587, 993, 995 };
    private static readonly TimeSpan BeaconWindow = TimeSpan.FromMinutes(5);
    private const int BeaconMinCount = 5;
    private const double BeaconMaxRelativeDeviation = 0.10;

    private readonly ILogger<NetworkDetector> _logger;
    private readonly IBaselinePorts _baseline;
    private readonly Dictionary<(int Pid, string Ip, int Port), List<DateTimeOffset>> _beacons = new();
    private readonly object _lock = new();

    public NetworkDetector(ILogger<NetworkDetector> logger, IBaselinePorts baseline)
    {
        _logger = logger;
        _baseline = baseline;
    }

    public string Name => "D03.NetworkDetector";
    public string ModuleCode => "D03";

    public bool Handles(SecurityEvent securityEvent) =>
        securityEvent.Source == "D03.Network"
        && securityEvent.Kind is "ConnectionOpened" or "PortListening";

    public Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent ev, CancellationToken ct)
    {
        var findings = new List<Finding>();
        try
        {
            if (ev.Kind == "PortListening") AnalyzeListening(ev, findings);
            else if (ev.Kind == "ConnectionOpened") AnalyzeConnection(ev, findings);
        }
        catch (Exception ex)
        {
            // Un détecteur ne fait jamais tomber le service (8.1).
            _logger.LogError(ex, "D03 : erreur dans NetworkDetector.");
        }
        return Task.FromResult<IReadOnlyList<Finding>>(findings);
    }

    // D03-LISTEN-NEW : port en écoute absent de la baseline, ouvert sur 0.0.0.0.
    private void AnalyzeListening(SecurityEvent ev, List<Finding> findings)
    {
        if (Get(ev, "LocalAddress") != "0.0.0.0") return;
        if (!int.TryParse(Get(ev, "LocalPort"), out int port) || _baseline.Contains(port)) return;

        string? image = Get(ev, "ImagePath") ?? ev.Path;
        bool risky = image is not null && ImagePaths.IsRiskyLocation(image);
        findings.Add(New(ev, "D03-LISTEN-NEW", risky ? Severity.High : Severity.Medium, risky ? 0.7 : 0.5,
            $"Un programme attend des connexions entrantes sur le port {port}, qui n'était pas ouvert auparavant."));
    }

    private void AnalyzeConnection(SecurityEvent ev, List<Finding> findings)
    {
        string? remote = Get(ev, "RemoteAddress");
        if (!IpClassifier.IsPublic(remote)) return;
        if (!int.TryParse(Get(ev, "RemotePort"), out int port)) return;

        // D03-CONN-RARE-PORT
        if (!CommonPorts.Contains(port))
            findings.Add(New(ev, "D03-CONN-RARE-PORT", Severity.Low, 0.3,
                $"Connexion vers une adresse publique sur un port inhabituel ({port})."));

        // D03-CONN-UNKNOWN-APP : image connue et située hors de Program Files et de Windows.
        // Image illisible (accès refusé) : on ne juge pas.
        string? image = Get(ev, "ImagePath") ?? ev.Path;
        if (image is not null && !ImagePaths.IsUnderTrustedRoots(image))
            findings.Add(New(ev, "D03-CONN-UNKNOWN-APP", Severity.Low, 0.2,
                "Un programme installé hors des dossiers habituels se connecte à Internet."));

        // D03-BEACONING
        if (ev.ProcessId is int pid && IsBeaconing(ev.Timestamp, pid, remote!, port))
            findings.Add(New(ev, "D03-BEACONING", Severity.Medium, 0.5,
                "Un programme contacte la même adresse à intervalles très réguliers."));
    }

    /// <summary>Au moins 5 connexions vers la même IP et le même port, depuis le même processus, en 5 minutes,
    /// à intervalles réguliers (écart-type inférieur à 10 % de la moyenne).</summary>
    private bool IsBeaconing(DateTimeOffset when, int pid, string ip, int port)
    {
        lock (_lock)
        {
            var key = (pid, ip, port);
            if (!_beacons.TryGetValue(key, out var times))
            {
                times = new List<DateTimeOffset>();
                _beacons[key] = times;
            }
            times.Add(when);
            times.RemoveAll(t => when - t > BeaconWindow);
            if (_beacons.Count > 2000) Purge(when);
            if (times.Count < BeaconMinCount) return false;

            var ordered = times.OrderBy(t => t).ToList();
            var gaps = new List<double>();
            for (int i = 1; i < ordered.Count; i++) gaps.Add((ordered[i] - ordered[i - 1]).TotalSeconds);

            double mean = gaps.Average();
            if (mean <= 0) return false;
            double std = Math.Sqrt(gaps.Sum(g => (g - mean) * (g - mean)) / gaps.Count);
            if (std >= BeaconMaxRelativeDeviation * mean) return false;

            times.Clear();   // une seule alerte par série
            return true;
        }
    }

    private void Purge(DateTimeOffset now)
    {
        foreach (var key in _beacons
            .Where(kv => kv.Value.Count == 0 || now - kv.Value.Max() > BeaconWindow)
            .Select(kv => kv.Key).ToList())
            _beacons.Remove(key);
    }

    private static string? Get(SecurityEvent ev, string key) => ev.Data.TryGetValue(key, out var v) ? v : null;

    private static Finding New(SecurityEvent ev, string ruleId, Severity severity, double confidence, string summary) =>
        new(Guid.NewGuid(), ev.Id, ruleId, severity, confidence, summary);
}
