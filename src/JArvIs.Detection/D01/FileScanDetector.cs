using System.Collections.Concurrent;
using System.Collections.Frozen;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Detection.D01.Hashing;
using JArvIs.Detection.D01.Heuristics;
using JArvIs.Detection.D01.Trust;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01;

/// <summary>Détecteur D01 — Analyse de fichiers (hash, moteur de règles, heuristiques PE).</summary>
public sealed class FileScanDetector : IDetector, IDisposable
{
    private const long MaxFileSize = 200L * 1024 * 1024; // 200 Mo
    private const int MaxFindings = 10;
    private const int MaxRecentScansBeforePrune = 1024;
    private const double RuleMatchConfidence = 0.95;
    private static readonly TimeSpan RescanCooldown = TimeSpan.FromMinutes(5);

    private static readonly FrozenSet<string> ScanExtensions = new[]
    {
        ".exe", ".dll", ".scr", ".com", ".msi", ".sys",
        ".js", ".jse", ".vbs", ".vbe", ".wsf",
        ".ps1", ".bat", ".cmd", ".hta", ".jar", ".lnk", ".iso"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly FileHashService _hashService;
    private readonly IWhitelist _whitelist;
    private readonly KnownBadHashStore _knownBad;
    private readonly IRuleEngine _ruleEngine;
    private readonly PeAnalyzer _peAnalyzer;
    private readonly IAuthenticodeVerifier _authenticodeVerifier;
    private readonly IMotwReader _motwReader;
    private readonly ILogger<FileScanDetector> _logger;
    private readonly Func<string, long>? _fileLengthProvider;
    private readonly TimeProvider _timeProvider;
    private readonly string _winDirPrefix;
    private readonly SemaphoreSlim _semaphore = new(2);
    private readonly ConcurrentDictionary<(string Path, string Hash), DateTime> _recentScans =
        new(ScanKeyComparer.Instance);

    public string Name => "Analyse de fichiers";
    public string ModuleCode => "D01";

    public FileScanDetector(
        FileHashService hashService,
        IWhitelist whitelist,
        KnownBadHashStore knownBad,
        IRuleEngine ruleEngine,
        PeAnalyzer peAnalyzer,
        IAuthenticodeVerifier authenticodeVerifier,
        IMotwReader motwReader,
        ILogger<FileScanDetector> logger,
        Func<string, long>? fileLengthProvider = null,
        TimeProvider? timeProvider = null)
    {
        _hashService = hashService;
        _whitelist = whitelist;
        _knownBad = knownBad;
        _ruleEngine = ruleEngine;
        _peAnalyzer = peAnalyzer;
        _authenticodeVerifier = authenticodeVerifier;
        _motwReader = motwReader;
        _logger = logger;
        _fileLengthProvider = fileLengthProvider;
        _timeProvider = timeProvider ?? TimeProvider.System;

        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        _winDirPrefix = string.IsNullOrEmpty(winDir)
            ? string.Empty
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(winDir)) + Path.DirectorySeparatorChar;
    }

    public bool Handles(SecurityEvent securityEvent)
    {
        return securityEvent.Kind switch
        {
            "ProcessStarted" => !IsSystemProcess(securityEvent),
            "FileDownloaded" => true,
            "ScanRequested" => true,
            "FileCreated" or "FileModified" => HasScanExtension(securityEvent.Path),
            _ => false
        };
    }

    public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        try
        {
            // Étape 1 : vérifier le chemin, l'exclusion %WINDIR%, l'existence et la taille
            var filePath = securityEvent.Path;
            if (string.IsNullOrWhiteSpace(filePath))
            {
                _logger.LogDebug("Événement {Id} ignoré : chemin absent.", securityEvent.Id);
                return [];
            }

            var fullPath = Path.GetFullPath(filePath);

            if (!string.IsNullOrEmpty(_winDirPrefix) &&
                fullPath.StartsWith(_winDirPrefix, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("Événement {Id} ignoré : fichier sous le répertoire Windows ({Chemin}).",
                    securityEvent.Id, fullPath);
                return [];
            }

            var fileInfo = new FileInfo(fullPath);
            if (!fileInfo.Exists)
            {
                _logger.LogDebug("Événement {Id} ignoré : fichier introuvable ({Chemin}).",
                    securityEvent.Id, fullPath);
                return [];
            }

            var length = _fileLengthProvider is not null ? _fileLengthProvider(fullPath) : fileInfo.Length;
            if (length <= 0)
            {
                _logger.LogDebug("Événement {Id} ignoré : fichier vide ({Chemin}).",
                    securityEvent.Id, fullPath);
                return [];
            }

            if (length > MaxFileSize)
            {
                _logger.LogDebug("Événement {Id} ignoré : fichier trop volumineux ({Taille} octets, max {Max}).",
                    securityEvent.Id, length, MaxFileSize);
                return [];
            }

            // Étape 2 : limiter la concurrence à 2 analyses simultanées
            await _semaphore.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                // Étape 3 : calculer le hash et vérifier le délai de grâce de 5 minutes
                var hash = await _hashService.ComputeHashAsync(fullPath, ct).ConfigureAwait(false);
                if (hash is null)
                {
                    _logger.LogWarning("Événement {Id} ignoré : impossible de calculer le hash de {Chemin}.",
                        securityEvent.Id, fullPath);
                    return [];
                }

                var scanKey = (fullPath, hash);
                var now = _timeProvider.GetUtcNow().UtcDateTime;
                if (_recentScans.TryGetValue(scanKey, out var lastScan) &&
                    now - lastScan < RescanCooldown)
                {
                    _logger.LogDebug("Analyse de {Chemin} ignorée : déjà analysé il y a moins de 5 minutes.",
                        fullPath);
                    return [];
                }

                _recentScans[scanKey] = now;
                PruneExpiredScansIfNeeded(now);

                var findings = new List<Finding>();

                // Étape 4 : vérifier la liste blanche (court-circuite tout le reste)
                if (_whitelist.Contains(hash))
                {
                    findings.Add(new Finding(
                        Guid.NewGuid(),
                        securityEvent.Id,
                        "D01-TRUST-KNOWN-GOOD-HASH",
                        Severity.Info,
                        1.0,
                        $"Fichier reconnu dans la liste blanche (SHA-256 : {hash})."));
                    return findings;
                }

                // Étape 5 : vérifier les hash dangereux
                if (_knownBad.TryGetName(hash, out var threatName))
                {
                    var summary = string.IsNullOrEmpty(threatName)
                        ? $"Hash dangereux détecté (SHA-256 : {hash})."
                        : $"Hash dangereux détecté : {threatName} (SHA-256 : {hash}).";

                    findings.Add(new Finding(
                        Guid.NewGuid(),
                        securityEvent.Id,
                        "D01-HASH-KNOWN-BAD",
                        Severity.Critical,
                        1.0,
                        summary));
                }

                // Étape 6 : appliquer le moteur de règles sur le contenu du fichier
                var ruleMatches = _ruleEngine.ScanFile(fullPath);
                foreach (var match in ruleMatches)
                {
                    findings.Add(new Finding(
                        Guid.NewGuid(),
                        securityEvent.Id,
                        match.RuleId,
                        match.Severity,
                        RuleMatchConfidence,
                        $"Règle {match.RuleId} : {match.Description}"));
                }

                // Étape 7 : si le fichier commence par "MZ" et se lit comme un PE,
                // lancer PeAnalyzer puis AuthenticodeVerifier
                if (_peAnalyzer.TryAnalyze(fullPath, securityEvent.Id, out var peFindings))
                {
                    findings.AddRange(peFindings);

                    var sig = _authenticodeVerifier.Verify(fullPath);
                    if (sig.IsValid && string.Equals(sig.Publisher, "Microsoft", StringComparison.OrdinalIgnoreCase))
                    {
                        findings.Add(new Finding(
                            Guid.NewGuid(),
                            securityEvent.Id,
                            "D01-TRUST-MS-SIGNED",
                            Severity.Info,
                            1.0,
                            "Fichier signé par Microsoft Corporation."));
                    }
                    else if (!sig.IsValid)
                    {
                        findings.Add(new Finding(
                            Guid.NewGuid(),
                            securityEvent.Id,
                            "D01-HEUR-UNSIGNED",
                            Severity.Low,
                            0.25,
                            "Fichier PE sans signature Authenticode valide."));
                    }
                    // Signature valide d'un autre éditeur : aucun finding de signature
                }

                // Étape 8 : MOTW et emplacement à risque
                if (_motwReader.IsFromInternet(fullPath))
                {
                    findings.Add(new Finding(
                        Guid.NewGuid(),
                        securityEvent.Id,
                        "D01-HEUR-FROM-INTERNET",
                        Severity.Low,
                        0.3,
                        "Fichier téléchargé depuis Internet (Zone.Identifier présent)."));
                }

                var locationFinding = LocationRisk.Evaluate(fullPath, securityEvent.Id);
                if (locationFinding is not null)
                    findings.Add(locationFinding);

                // Tronquer à 10 findings maximum en gardant les plus graves en priorité
                if (findings.Count > MaxFindings)
                {
                    return findings
                        .OrderByDescending(f => f.Severity)
                        .Take(MaxFindings)
                        .ToList();
                }

                return findings;
            }
            finally
            {
                _semaphore.Release();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Un détecteur ne doit jamais faire tomber le service.
            _logger.LogError(ex, "Erreur inattendue dans le détecteur D01 pour l'événement {Id}.",
                securityEvent.Id);
            return [];
        }
    }

    private void PruneExpiredScansIfNeeded(DateTime now)
    {
        if (_recentScans.Count <= MaxRecentScansBeforePrune)
            return;

        foreach (var entry in _recentScans)
        {
            if (now - entry.Value >= RescanCooldown)
                _recentScans.TryRemove(entry.Key, out _);
        }
    }

    private static bool IsSystemProcess(SecurityEvent securityEvent)
    {
        return securityEvent.Data is not null &&
               securityEvent.Data.TryGetValue("IsSystem", out var isSystem) &&
               string.Equals(isSystem, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasScanExtension(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var ext = Path.GetExtension(path);
        return ScanExtensions.Contains(ext);
    }

    public void Dispose() => _semaphore.Dispose();

    private sealed class ScanKeyComparer : IEqualityComparer<(string Path, string Hash)>
    {
        public static readonly ScanKeyComparer Instance = new();

        public bool Equals((string Path, string Hash) x, (string Path, string Hash) y)
            => string.Equals(x.Path, y.Path, StringComparison.OrdinalIgnoreCase)
               && string.Equals(x.Hash, y.Hash, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Path, string Hash) obj)
            => HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Hash));
    }
}
