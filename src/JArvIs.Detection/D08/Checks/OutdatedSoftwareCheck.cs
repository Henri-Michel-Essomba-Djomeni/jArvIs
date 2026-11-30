using System.Text.Json;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Detection.D08.Sources;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-OUTDATED-SOFTWARE : compare les versions installées à rules/min-versions.json.</summary>
public sealed class OutdatedSoftwareCheck : IAuditCheck
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string PendingMarker = "A_RELEVER";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IRegistryReader _registry;
    private readonly JArvIsPaths _paths;
    private readonly ILogger<OutdatedSoftwareCheck> _logger;

    public OutdatedSoftwareCheck(
        IRegistryReader registry,
        JArvIsPaths paths,
        ILogger<OutdatedSoftwareCheck> logger)
    {
        _registry = registry;
        _paths = paths;
        _logger = logger;
    }

    public string Id => "D08-OUTDATED-SOFTWARE";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var minVersionsPath = Path.Combine(_paths.Rules, "min-versions.json");
        if (!File.Exists(minVersionsPath))
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Logiciels obsolètes",
                AuditStatus.Unknown,
                Severity.Info,
                "Le fichier de référence rules/min-versions.json est absent.",
                "Déployer rules/min-versions.json dans le dossier des règles pour activer ce contrôle."));
        }

        MinVersionsFile? config;
        try
        {
            var json = File.ReadAllText(minVersionsPath);
            config = JsonSerializer.Deserialize<MinVersionsFile>(json, JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Impossible de lire ou désérialiser {Chemin}.", minVersionsPath);
            return Task.FromResult(new AuditItem(
                Id,
                "Logiciels obsolètes",
                AuditStatus.Unknown,
                Severity.Info,
                "Le fichier rules/min-versions.json est illisible ou mal formé.",
                "Vérifier la syntaxe JSON de rules/min-versions.json."));
        }

        if (config?.Logiciels is null || config.Logiciels.Count == 0)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Logiciels obsolètes",
                AuditStatus.Pass,
                Severity.Info,
                "Aucune règle de version minimale active dans min-versions.json.",
                "Aucune action requise."));
        }

        var installed = ReadInstalledSoftware();
        var outdated = new List<string>();
        var seenOutdated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in config.Logiciels)
        {
            ct.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(entry.Nom) ||
                string.IsNullOrWhiteSpace(entry.VersionMinimale) ||
                string.Equals(entry.VersionMinimale.Trim(), PendingMarker, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!Version.TryParse(entry.VersionMinimale.Trim(), out var rawMinVersion))
            {
                _logger.LogDebug("Version minimale ignorée (format non reconnu) pour {Logiciel} : {Version}.",
                    entry.Nom, entry.VersionMinimale);
                continue;
            }

            var minVersion = NormalizeVersion(rawMinVersion);

            foreach (var (displayName, displayVersion) in installed)
            {
                if (!displayName.Contains(entry.Nom, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!Version.TryParse(displayVersion.Trim(), out var rawInstalledVersion))
                    continue;

                if (NormalizeVersion(rawInstalledVersion) < minVersion)
                {
                    var label = $"{displayName} ({displayVersion} < {entry.VersionMinimale})";
                    if (seenOutdated.Add(label))
                        outdated.Add(label);
                }
            }
        }

        if (outdated.Count == 0)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Logiciels obsolètes",
                AuditStatus.Pass,
                Severity.Info,
                "Aucun logiciel installé sous sa version minimale connue.",
                "Aucune action requise."));
        }

        return Task.FromResult(new AuditItem(
            Id,
            "Logiciels obsolètes",
            AuditStatus.Warn,
            Severity.Medium,
            $"Logiciel(s) obsolète(s) détecté(s) : {string.Join(" ; ", outdated)}.",
            "Mettre à jour les logiciels listés vers leur dernière version stable depuis le site officiel de chaque éditeur."));
    }

    private List<(string Name, string Version)> ReadInstalledSoftware()
    {
        var result = new List<(string, string)>();
        ReadUninstallView(RegistryView.Registry64, result);
        ReadUninstallView(RegistryView.Registry32, result);
        return result;
    }

    private void ReadUninstallView(RegistryView view, List<(string, string)> result)
    {
        var subKeys = _registry.GetSubKeyNames(RegistryHive.LocalMachine, view, UninstallKey);
        if (subKeys is null)
            return;

        foreach (var subKey in subKeys)
        {
            var fullSubKey = $@"{UninstallKey}\{subKey}";
            var name = _registry.GetValue(RegistryHive.LocalMachine, view, fullSubKey, "DisplayName") as string;
            var version = _registry.GetValue(RegistryHive.LocalMachine, view, fullSubKey, "DisplayVersion") as string;
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(version))
                result.Add((name.Trim(), version.Trim()));
        }
    }

    private static Version NormalizeVersion(Version v) =>
        new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

    private sealed record MinVersionsFile(
        string? ReleveLe,
        string? Source,
        IReadOnlyList<MinVersionEntry>? Logiciels);

    private sealed record MinVersionEntry(string? Nom, string? VersionMinimale);
}
