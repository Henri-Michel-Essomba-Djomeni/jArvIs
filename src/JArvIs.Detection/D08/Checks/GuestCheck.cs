using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-GUEST : vérifie que le compte local Guest est désactivé.</summary>
public sealed class GuestCheck : IAuditCheck
{
    internal const string WmiNamespace = @"root\CIMV2";
    internal const string WqlQuery = "SELECT Disabled FROM Win32_UserAccount WHERE LocalAccount = TRUE AND Name = 'Guest'";

    private readonly IWmiReader _wmi;

    public GuestCheck(IWmiReader wmi) => _wmi = wmi;

    public string Id => "D08-GUEST";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rows = _wmi.Query(WmiNamespace, WqlQuery);
        if (rows is null || rows.Count == 0 ||
            !rows[0].TryGetValue("Disabled", out var raw) ||
            !SourceValueConverter.TryToBoolean(raw, out var disabled))
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Compte local Invité (Guest)",
                AuditStatus.Unknown,
                Severity.Info,
                "Le compte local Guest n'a pas été trouvé ou son statut n'a pas pu être lu via WMI.",
                "Vérifier l'état du compte invité dans la gestion des utilisateurs locaux (lusrmgr.msc)."));
        }

        var item = disabled
            ? new AuditItem(
                Id,
                "Compte local Invité (Guest)",
                AuditStatus.Pass,
                Severity.Info,
                "Le compte local Guest est désactivé.",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Compte local Invité (Guest)",
                AuditStatus.Warn,
                Severity.Medium,
                "Le compte local Guest est activé.",
                "Désactiver le compte Guest via « net user Guest /active:no » ou lusrmgr.msc.");

        return Task.FromResult(item);
    }
}
