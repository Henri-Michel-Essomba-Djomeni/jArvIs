using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;
using Microsoft.Win32;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-SMB1 : vérifie la désactivation du protocole obsolète SMBv1.</summary>
public sealed class Smb1Check : IAuditCheck
{
    private const string LanmanParametersKey = @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";

    private readonly IRegistryReader _registry;

    public Smb1Check(IRegistryReader registry) => _registry = registry;

    public string Id => "D08-SMB1";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var raw = _registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64, LanmanParametersKey, "SMB1");
        if (raw is null || !SourceValueConverter.TryToInt32(raw, out var smb1))
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Protocole SMBv1",
                AuditStatus.Unknown,
                Severity.Info,
                "La valeur de registre SMB1 est absente ; l'état du serveur SMBv1 est indéterminé.",
                "Vérifier la désactivation de SMBv1 via PowerShell (Get-SmbServerConfiguration | Select EnableSMB1Protocol)."));
        }

        var item = smb1 == 0
            ? new AuditItem(
                Id,
                "Protocole SMBv1",
                AuditStatus.Pass,
                Severity.Info,
                "Le protocole SMBv1 est explicitement désactivé dans le registre (SMB1 = 0).",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Protocole SMBv1",
                AuditStatus.Fail,
                Severity.High,
                $"Le protocole vulnérable SMBv1 est activé (SMB1 = {smb1}).",
                "Désactiver SMBv1 via Set-SmbServerConfiguration -EnableSMB1Protocol $false et supprimer la fonctionnalité Windows SMB 1.0.");

        return Task.FromResult(item);
    }
}
