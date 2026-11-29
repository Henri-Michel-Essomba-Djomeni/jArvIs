using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-AUTOLOGON : détecte l'ouverture de session automatique avec mot de passe stocké.</summary>
public sealed class AutologonCheck : IAuditCheck
{
    private const string WinlogonKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";

    private readonly IRegistryReader _registry;

    public AutologonCheck(IRegistryReader registry) => _registry = registry;

    public string Id => "D08-AUTOLOGON";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var autoLogonRaw = _registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, WinlogonKey, "AutoAdminLogon");
        var defaultPwdRaw = _registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, WinlogonKey, "DefaultPassword");

        var autoLogonEnabled = (autoLogonRaw is string s && string.Equals(s.Trim(), "1", StringComparison.Ordinal))
                               || (SourceValueConverter.TryToInt32(autoLogonRaw, out var i) && i == 1);
        var hasPassword = defaultPwdRaw is string pwd && !string.IsNullOrEmpty(pwd);

        var item = autoLogonEnabled && hasPassword
            ? new AuditItem(
                Id,
                "Connexion automatique (Autologon)",
                AuditStatus.Fail,
                Severity.High,
                "La connexion automatique (AutoAdminLogon = 1) est activée avec une valeur DefaultPassword présente dans Winlogon.",
                "Désactiver AutoAdminLogon (0) et supprimer la valeur DefaultPassword de la clé Winlogon.")
            : new AuditItem(
                Id,
                "Connexion automatique (Autologon)",
                AuditStatus.Pass,
                Severity.Info,
                "Aucune connexion automatique avec mot de passe stocké n'est configurée.",
                "Aucune action requise.");

        return Task.FromResult(item);
    }
}
