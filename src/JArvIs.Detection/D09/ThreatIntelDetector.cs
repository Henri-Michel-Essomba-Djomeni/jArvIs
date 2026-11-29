using System.Collections.Frozen;
using System.Net;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Detection.D01.Hashing;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D09;

/// <summary>Détecteur D09 — Réputation de fichiers et d'adresses IP (chapitre 23).</summary>
public sealed class ThreatIntelDetector : IDetector
{
    private const int FileBadThreshold = 5;
    private const int IpBadThreshold = 3;

    private static readonly FrozenSet<string> HandledKinds = new[]
    {
        "ProcessStarted",
        "FileDownloaded",
        "ScanRequested",
        "ConnectionOpened"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private readonly FileHashService _hashService;
    private readonly IntelLists _intelLists;
    private readonly VirusTotalClient _vtClient;
    private readonly IIntelCache _cache;
    private readonly ILogger<ThreatIntelDetector> _logger;

    public string Name => "Réputation";
    public string ModuleCode => "D09";

    public ThreatIntelDetector(
        FileHashService hashService,
        IntelLists intelLists,
        VirusTotalClient vtClient,
        IIntelCache cache,
        ILogger<ThreatIntelDetector> logger)
    {
        _hashService = hashService;
        _intelLists = intelLists;
        _vtClient = vtClient;
        _cache = cache;
        _logger = logger;
    }

    public bool Handles(SecurityEvent securityEvent)
    {
        if (!HandledKinds.Contains(securityEvent.Kind))
            return false;

        if (string.Equals(securityEvent.Kind, "ProcessStarted", StringComparison.OrdinalIgnoreCase))
            return !IsSystemProcess(securityEvent);

        return true;
    }

    public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent ev, CancellationToken ct)
    {
        try
        {
            return ev.Kind switch
            {
                "ProcessStarted" => await AnalyzeProcessAsync(ev, ct).ConfigureAwait(false),
                "FileDownloaded" => await AnalyzeFileAsync(ev, ct).ConfigureAwait(false),
                "ScanRequested" => await AnalyzeScanAsync(ev, ct).ConfigureAwait(false),
                "ConnectionOpened" => await AnalyzeConnectionAsync(ev, ct).ConfigureAwait(false),
                _ => []
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D09 : erreur dans ThreatIntelDetector pour l'événement {EventId}.", ev.Id);
            return [];
        }
    }

    private async Task<IReadOnlyList<Finding>> AnalyzeProcessAsync(SecurityEvent ev, CancellationToken ct)
    {
        if (IsSystemProcess(ev))
            return [];

        var hash = await ResolveHashAsync(ev, ct).ConfigureAwait(false);
        if (hash is null)
            return [];

        return await LookupHashAsync(ev, hash, ct).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<Finding>> AnalyzeFileAsync(SecurityEvent ev, CancellationToken ct)
    {
        var hash = await ResolveHashAsync(ev, ct).ConfigureAwait(false);
        if (hash is null)
            return [];

        return await LookupHashAsync(ev, hash, ct).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<Finding>> AnalyzeScanAsync(SecurityEvent ev, CancellationToken ct)
    {
        var hash = await ResolveHashAsync(ev, ct).ConfigureAwait(false);
        if (hash is null)
            return [];

        return await LookupHashAsync(ev, hash, ct).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<Finding>> AnalyzeConnectionAsync(SecurityEvent ev, CancellationToken ct)
    {
        var remoteStr = GetData(ev, "RemoteAddress");
        if (remoteStr is null || !IPAddress.TryParse(remoteStr.Trim(), out var parsedIp))
            return [];

        var remoteIp = parsedIp.IsIPv4MappedToIPv6 ? parsedIp.MapToIPv4() : parsedIp;

        // Une IP privée, loopback, link-local, multicast ou non spécifiée n'est jamais envoyée en ligne.
        if (IpPrivacyFilter.IsNonRoutable(remoteIp))
            return [];

        // Vérifier d'abord la liste noire locale (fonctionne même sans clé API, y compris 203.0.113.50).
        if (_intelLists.Contains(remoteIp))
        {
            return
            [
                new Finding(
                    Guid.NewGuid(),
                    ev.Id,
                    "D09-REP-BAD-IP",
                    Severity.High,
                    0.9,
                    $"L'adresse IP {remoteIp} figure dans la liste noire locale.")
            ];
        }

        // Ne pas interroger en ligne si le processus appartient au système ou à Program Files / WINDIR.
        if (ev.ProcessId is 0 or 4)
            return [];

        var imagePath = GetData(ev, "ImagePath") ?? ev.Path ?? GetData(ev, "ProcessPath") ?? GetData(ev, "Path");
                // Chemin du processus inconnu (processus protégé ou terminé) : on ne peut pas prouver
        // qu'il n'est pas un processus système, donc aucune requête en ligne (économie de quota).
        if (string.IsNullOrWhiteSpace(imagePath))
            return [];
        if (IpPrivacyFilter.IsSystemProcessPath(imagePath))
            return [];

        var canonicalIp = remoteIp.ToString();
        var result = await _cache.TryGetAsync("ip", canonicalIp, ct).ConfigureAwait(false);
        if (result is null && _vtClient.IsActive)
        {
            result = await _vtClient.LookupIpAsync(canonicalIp, ct).ConfigureAwait(false);
            if (result is not null)
                await _cache.SetAsync("ip", canonicalIp, result, ct).ConfigureAwait(false);
        }

        return result is null ? [] : ToFindings(ev, result, isIp: true, $"l'adresse IP {remoteIp}");
    }

    private async Task<string?> ResolveHashAsync(SecurityEvent ev, CancellationToken ct)
    {
        var path = ev.Path ?? GetData(ev, "Path") ?? GetData(ev, "ImagePath");
        if (!string.IsNullOrWhiteSpace(path))
        {
            var computed = await _hashService.ComputeHashAsync(path, ct).ConfigureAwait(false);
            if (computed is not null)
                return computed.ToLowerInvariant();
        }

        return string.IsNullOrWhiteSpace(ev.Sha256) ? null : ev.Sha256.Trim().ToLowerInvariant();
    }

    private async Task<IReadOnlyList<Finding>> LookupHashAsync(SecurityEvent ev, string hash, CancellationToken ct)
    {
        var result = await _cache.TryGetAsync("hash", hash, ct).ConfigureAwait(false);
        if (result is null && _vtClient.IsActive)
        {
            result = await _vtClient.LookupHashAsync(hash, ct).ConfigureAwait(false);
            if (result is not null)
                await _cache.SetAsync("hash", hash, result, ct).ConfigureAwait(false);
        }

        var shortHash = hash.Length > 12 ? hash[..12] + "…" : hash;
        return result is null ? [] : ToFindings(ev, result, isIp: false, $"le fichier ({shortHash})");
    }

    private static List<Finding> ToFindings(SecurityEvent ev, IntelResult result, bool isIp, string subject)
    {
        var findings = new List<Finding>();
        int badThreshold = isIp ? IpBadThreshold : FileBadThreshold;

        if (result.Verdict == IntelVerdict.Bad || result.MaliciousCount >= badThreshold)
        {
            findings.Add(new Finding(
                Guid.NewGuid(),
                ev.Id,
                isIp ? "D09-REP-BAD-IP" : "D09-REP-BAD-HASH",
                Severity.High,
                0.9,
                $"Réputation malveillante pour {subject} : {result.MaliciousCount} moteurs malveillants sur {result.TotalEngines}."));
            return findings;
        }

        switch (result.Verdict)
        {
            case IntelVerdict.Suspicious:
                findings.Add(new Finding(
                    Guid.NewGuid(),
                    ev.Id,
                    "D09-REP-SUSPICIOUS",
                    Severity.Medium,
                    0.5,
                    $"Réputation suspecte pour {subject} : {result.MaliciousCount} moteurs malveillants et {result.SuspiciousCount} suspects sur {result.TotalEngines}."));
                break;

            case IntelVerdict.Unknown:
                findings.Add(new Finding(
                    Guid.NewGuid(),
                    ev.Id,
                    "D09-REP-UNKNOWN",
                    Severity.Low,
                    0.3,
                    isIp
                        ? $"Réputation inconnue pour {subject} : adresse non répertoriée en ligne."
                        : $"Réputation inconnue pour {subject} : fichier jamais vu en ligne."));
                break;

            case IntelVerdict.Clean:
                findings.Add(new Finding(
                    Guid.NewGuid(),
                    ev.Id,
                    "D09-REP-CLEAN",
                    Severity.Info,
                    1.0,
                    $"Réputation fiable pour {subject} : 0 détection malveillante sur {result.TotalEngines} moteurs."));
                break;
        }

        return findings;
    }

    private static bool IsSystemProcess(SecurityEvent ev)
    {
        if (ev.ProcessId is 0 or 4)
            return true;

        var isSystemFlag = GetData(ev, "IsSystem");
        if (isSystemFlag is not null)
        {
            if (string.Equals(isSystemFlag, "true", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(isSystemFlag, "false", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var path = ev.Path ?? GetData(ev, "ImagePath") ?? GetData(ev, "Path");
        return IpPrivacyFilter.IsWindowsDirectoryPath(path);
    }

    private static string? GetData(SecurityEvent ev, string key) =>
        ev.Data is not null && ev.Data.TryGetValue(key, out var value) ? value : null;
}
