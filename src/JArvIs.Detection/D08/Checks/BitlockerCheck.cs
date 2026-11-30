using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-BITLOCKER : vérifie le chiffrement BitLocker du volume système C:.</summary>
public sealed class BitlockerCheck : IAuditCheck
{
    internal const string WmiNamespace = @"root\CIMV2\Security\MicrosoftVolumeEncryption";
    internal const string WqlQuery = "SELECT ProtectionStatus FROM Win32_EncryptableVolume WHERE DriveLetter = 'C:'";

    private readonly IWmiReader _wmi;

    public BitlockerCheck(IWmiReader wmi) => _wmi = wmi;

    public string Id => "D08-BITLOCKER";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rows = _wmi.Query(WmiNamespace, WqlQuery);
        if (rows is null)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Chiffrement BitLocker (C:)",
                AuditStatus.Unknown,
                Severity.Info,
                "L'espace de noms WMI BitLocker est absent sur ce système.",
                "Vérifier si le chiffrement de lecteur BitLocker est pris en charge par cette édition de Windows."));
        }

        if (rows.Count == 0 ||
            !rows[0].TryGetValue("ProtectionStatus", out var raw) ||
            !SourceValueConverter.TryToInt32(raw, out var status))
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Chiffrement BitLocker (C:)",
                AuditStatus.Unknown,
                Severity.Info,
                "L'état de protection BitLocker du lecteur C: n'a pas pu être lu.",
                "Vérifier l'état de BitLocker dans le Panneau de configuration ou via manage-bde -status."));
        }

        var item = status == 1
            ? new AuditItem(
                Id,
                "Chiffrement BitLocker (C:)",
                AuditStatus.Pass,
                Severity.Info,
                "La protection BitLocker est active sur le lecteur C:.",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Chiffrement BitLocker (C:)",
                AuditStatus.Warn,
                Severity.Low,
                $"La protection BitLocker n'est pas active sur le lecteur C: (ProtectionStatus = {status}).",
                "Activer BitLocker sur le lecteur système C: et sauvegarder la clé de récupération.");

        return Task.FromResult(item);
    }
}
