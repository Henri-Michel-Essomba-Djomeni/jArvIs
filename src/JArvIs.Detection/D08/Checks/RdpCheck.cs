using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-RDP : vérifie que les connexions Bureau à distance sont refusées (fDenyTSConnections = 1).</summary>
public sealed class RdpCheck : IAuditCheck
{
    private const string TerminalServerKey = @"SYSTEM\CurrentControlSet\Control\Terminal Server";

    private readonly IRegistryReader _registry;

    public RdpCheck(IRegistryReader registry) => _registry = registry;

    public string Id => "D08-RDP";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var raw = _registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, TerminalServerKey, "fDenyTSConnections");
        var disabled = SourceValueConverter.TryToInt32(raw, out var deny) && deny == 1;

        var item = disabled
            ? new AuditItem(
                Id,
                "Bureau à distance (RDP)",
                AuditStatus.Pass,
                Severity.Info,
                "Le service Bureau à distance (RDP) est désactivé (fDenyTSConnections = 1).",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Bureau à distance (RDP)",
                AuditStatus.Warn,
                Severity.Medium,
                "Le Bureau à distance (RDP) est activé ou son refus explicite est absent.",
                "Désactiver le Bureau à distance dans Paramètres > Système > Bureau à distance s'il n'est pas indispensable.");

        return Task.FromResult(item);
    }
}
