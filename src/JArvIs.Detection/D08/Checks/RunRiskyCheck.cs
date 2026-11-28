using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-RUN-RISKY : détecte les entrées de démarrage pointant vers un dossier à risque.</summary>
public sealed class RunRiskyCheck : IAuditCheck
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunWow64Key = @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Run";

    private static readonly string[] RiskySegments =
    [
        @"\AppData\Local\Temp\",
        @"\Downloads\",
        @"\AppData\Roaming\"
    ];

    private readonly IRegistryReader _registry;

    public RunRiskyCheck(IRegistryReader registry) => _registry = registry;

    public string Id => "D08-RUN-RISKY";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var findings = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ScanRunKey(RegistryHive.LocalMachine, "HKLM (64 bits)", RunKey, findings, seen);
        ScanRunKey(RegistryHive.LocalMachine, "HKLM (32 bits)", RunWow64Key, findings, seen);

        var sids = _registry.GetLoadedUserProfileSids();
        if (sids is not null)
        {
            foreach (var sid in sids)
                ScanRunKey(RegistryHive.Users, $@"HKU\{sid}", $@"{sid}\{RunKey}", findings, seen);
        }

        var item = findings.Count == 0
            ? new AuditItem(
                Id,
                "Entrées de démarrage à risque",
                AuditStatus.Pass,
                Severity.Info,
                "Aucune entrée de démarrage Run ne pointe vers un emplacement à risque.",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Entrées de démarrage à risque",
                AuditStatus.Warn,
                Severity.Medium,
                $"Entrée(s) de démarrage pointant vers un emplacement à risque : {string.Join(" ; ", findings)}.",
                "Contrôler la légitimité de ces programmes dans le Gestionnaire des tâches (onglet Démarrage) et supprimer les entrées douteuses.");

        return Task.FromResult(item);
    }

    private void ScanRunKey(
        RegistryHive hive,
        string scopeLabel,
        string subKey,
        List<string> findings,
        HashSet<string> seen)
    {
        var values = _registry.GetValues(hive, RegistryView.Registry64, subKey);
        if (values is null)
            return;

        foreach (var (name, rawValue) in values)
        {
            if (rawValue is string command && ContainsRiskySegment(command))
            {
                var entry = $"{scopeLabel}\\{name}";
                if (seen.Add(entry))
                    findings.Add(entry);
            }
        }
    }

    private static bool ContainsRiskySegment(string value)
    {
        foreach (var segment in RiskySegments)
        {
            if (value.Contains(segment, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
