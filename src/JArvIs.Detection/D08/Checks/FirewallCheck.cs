using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-FIREWALL : vérifie que les trois profils du pare-feu Windows sont activés.</summary>
public sealed class FirewallCheck : IAuditCheck
{
    private const string PolicyBaseKey = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy";

    private static readonly (string SubKey, string Label)[] Profiles =
    [
        ("DomainProfile", "Domaine"),
        ("StandardProfile", "Privé"),
        ("PublicProfile", "Public")
    ];

    private readonly IRegistryReader _registry;

    public FirewallCheck(IRegistryReader registry) => _registry = registry;

    public string Id => "D08-FIREWALL";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var disabled = new List<string>();
        foreach (var (subKey, label) in Profiles)
        {
            var raw = _registry.GetValue(
                RegistryHive.LocalMachine,
                RegistryView.Registry64,
                $@"{PolicyBaseKey}\{subKey}",
                "EnableFirewall");

            if (!SourceValueConverter.TryToInt32(raw, out var value) || value != 1)
                disabled.Add(label);
        }

        var item = disabled.Count == 0
            ? new AuditItem(
                Id,
                "Pare-feu Windows",
                AuditStatus.Pass,
                Severity.Info,
                "Le pare-feu Windows est activé sur les trois profils réseau (Domaine, Privé, Public).",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Pare-feu Windows",
                AuditStatus.Fail,
                Severity.High,
                $"Le pare-feu Windows n'est pas activé sur le(s) profil(s) : {string.Join(", ", disabled)}.",
                "Activer le pare-feu Windows pour tous les profils réseau dans Sécurité Windows > Pare-feu et protection réseau.");

        return Task.FromResult(item);
    }
}
