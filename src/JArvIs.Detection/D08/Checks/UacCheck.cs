using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-UAC : vérifie l'activation du contrôle de compte utilisateur (EnableLUA = 1).</summary>
public sealed class UacCheck : IAuditCheck
{
    private const string SystemPoliciesKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";

    private readonly IRegistryReader _registry;

    public UacCheck(IRegistryReader registry) => _registry = registry;

    public string Id => "D08-UAC";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var raw = _registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, SystemPoliciesKey, "EnableLUA");
        var enabled = SourceValueConverter.TryToInt32(raw, out var value) && value == 1;

        var item = enabled
            ? new AuditItem(
                Id,
                "Contrôle de compte utilisateur (UAC)",
                AuditStatus.Pass,
                Severity.Info,
                "Le contrôle de compte utilisateur (UAC) est activé (EnableLUA = 1).",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Contrôle de compte utilisateur (UAC)",
                AuditStatus.Fail,
                Severity.High,
                "Le contrôle de compte utilisateur (UAC) est désactivé ou absent.",
                "Activer l'UAC dans le Panneau de configuration > Comptes d'utilisateurs > Modifier les paramètres de contrôle de compte d'utilisateur.");

        return Task.FromResult(item);
    }
}
