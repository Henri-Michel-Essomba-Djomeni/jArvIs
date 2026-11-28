using System.Globalization;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D06;

/// <summary>
/// Détecteur anti-ransomware en deux étapes (chapitre 20.3).
/// Étape 1 : FileModified / FileRenamed -> MassFileActivity (publié). Étape 2 : MassFileActivity -> D06-MASS-MODIFY.
/// L'attribution du processus (IoSampler) viendra au Jour 4.
/// </summary>
public sealed class RansomwareDetector : IDetector
{
    private const int MinEvents = 30;
    private const int MinFolders = 3;
    private const int SampleFiles = 10;
    private const int MinRenames = 20;
    private const double EntropyThreshold = 7.5;
    private const double EntropyRatioMin = 0.6;
    private const double ExtensionShareMin = 0.8;
    private const ulong MinWrittenBytes = 1_048_576;   // 1 Mo (20.4)
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CacheLife = TimeSpan.FromSeconds(2);

    private readonly ILogger<RansomwareDetector> _logger;
    private readonly IEventPublisher _publisher;
    private readonly TimeProvider _time;
    private readonly Func<string, double?> _entropyOf;
    private readonly IIoSampler? _ioSampler;
    private readonly ActivityWindow _window = new();
    private readonly Dictionary<string, (double? Value, DateTimeOffset At)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private DateTimeOffset? _lastAlert;

    public RansomwareDetector(ILogger<RansomwareDetector> logger, IEventPublisher publisher,
        TimeProvider? timeProvider = null, Func<string, double?>? entropyOf = null,
        IIoSampler? ioSampler = null)
    {
        _logger = logger;
        _publisher = publisher;
        _time = timeProvider ?? TimeProvider.System;
        _entropyOf = entropyOf ?? EntropySampler.Sample;
        _ioSampler = ioSampler;
    }

    public string Name => "D06.RansomwareDetector";
    public string ModuleCode => "D06";

    public bool Handles(SecurityEvent securityEvent) =>
        (securityEvent.Source == "D02.File" && securityEvent.Kind is "FileModified" or "FileRenamed")
        || (securityEvent.Source == "D06.Ransomware" && securityEvent.Kind == "MassFileActivity");

    public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent ev, CancellationToken ct)
    {
        var findings = new List<Finding>();
        try
        {
            if (!Handles(ev)) return findings;
            if (ev.Source == "D06.Ransomware")
            {
                StageTwo(ev, findings);
            }
            else
            {
                var alert = StageOne(ev);
                if (alert is not null) await _publisher.PublishAsync(alert);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Un détecteur ne fait jamais tomber le service (8.1).
            _logger.LogError(ex, "D06 : erreur dans RansomwareDetector.");
        }
        return findings;
    }

    // ---------- étape 1 ----------

    private SecurityEvent? StageOne(SecurityEvent ev)
    {
        string? path = ev.Path ?? Get(ev, "Path");
        if (path is null) return null;
        bool renamed = ev.Kind == "FileRenamed";
        string? oldPath = renamed ? (Get(ev, "OldPath") ?? "") : null;

        lock (_lock)
        {
            var now = _time.GetUtcNow();
            _window.Add(now, path, oldPath);

            if (_lastAlert is { } last && now - last < Cooldown) return null;
            if (_window.Count < MinEvents || _window.DistinctFolders < MinFolders) return null;

            double ratio = EntropyRatio(now);
            var (renames, extension, share) = _window.DominantRenameExtension();
            bool entropyOk = ratio >= EntropyRatioMin;
            bool extensionOk = renames >= MinRenames && share >= ExtensionShareMin;
            if (!entropyOk && !extensionOk) return null;

            _lastAlert = now;
            int? writer = FindWriter();
            var data = new Dictionary<string, string>
            {
                ["FileCount"] = _window.Count.ToString(CultureInfo.InvariantCulture),
                ["WindowSeconds"] = ((int)_window.Span.TotalSeconds).ToString(CultureInfo.InvariantCulture),
                ["DistinctFolders"] = _window.DistinctFolders.ToString(CultureInfo.InvariantCulture),
                ["EntropyRatio"] = ratio.ToString("0.00", CultureInfo.InvariantCulture),
                ["NewExtension"] = extensionOk ? extension : "",
            };
            if (writer is not null) data["Attribution"] = "io-counters";
            return new SecurityEvent(Guid.NewGuid(), now, "D06.Ransomware", "MassFileActivity",
                writer, null, null, data);
        }
    }

    /// <summary>Processus qui a le plus écrit sur les 10 dernières secondes (estimation, 20.4). Null si inconnu.</summary>
    private int? FindWriter()
    {
        if (_ioSampler is null) return null;
        try { return _ioSampler.TopWriter(_window.Span, MinWrittenBytes); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "D06 : attribution du processus impossible.");
            return null;
        }
    }

    /// <summary>Part des 10 derniers fichiers (lisibles) dont l'entropie atteint le seuil. Aucun lisible : 0.</summary>
    private double EntropyRatio(DateTimeOffset now)
    {
        if (_cache.Count > 500) _cache.Clear();
        int readable = 0, high = 0;
        foreach (var p in _window.RecentPaths(SampleFiles))
        {
            double? e;
            if (_cache.TryGetValue(p, out var c) && now - c.At < CacheLife) e = c.Value;
            else
            {
                e = _entropyOf(p);
                _cache[p] = (e, now);
            }
            if (e is null) continue;   // illisible : ignoré
            readable++;
            if (e.Value >= EntropyThreshold) high++;
        }
        return readable == 0 ? 0 : (double)high / readable;
    }

    // ---------- étape 2 ----------

    private static void StageTwo(SecurityEvent ev, List<Finding> findings)
    {
        double ratio = double.TryParse(Get(ev, "EntropyRatio"), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var r) ? r : 0;
        bool hasExtension = !string.IsNullOrEmpty(Get(ev, "NewExtension"));

        double confidence = 0.6 + (ratio >= EntropyRatioMin ? 0.2 : 0) + (hasExtension ? 0.2 : 0);
        findings.Add(new Finding(Guid.NewGuid(), ev.Id, "D06-MASS-MODIFY", Severity.Critical, confidence,
            "Un grand nombre de fichiers ont été modifiés ou renommés en quelques secondes, "
            + "comme le ferait un ransomware."));
    }

    private static string? Get(SecurityEvent ev, string key) => ev.Data.TryGetValue(key, out var v) ? v : null;
}
