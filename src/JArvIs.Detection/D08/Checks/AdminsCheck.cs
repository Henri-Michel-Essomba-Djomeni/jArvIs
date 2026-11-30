using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-ADMINS : vérifie le nombre de membres du groupe local Administrators.</summary>
public sealed class AdminsCheck : IAuditCheck
{
    private const string AdministratorsGroup = "Administrators";
    private const int MaxRecommendedMembers = 2;

    private readonly ILocalGroupReader _groupReader;

    public AdminsCheck(ILocalGroupReader groupReader) => _groupReader = groupReader;

    public string Id => "D08-ADMINS";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var count = _groupReader.GetMemberCount(AdministratorsGroup);
        if (count is null)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Membres du groupe Administrateurs",
                AuditStatus.Unknown,
                Severity.Info,
                "Impossible d'énumérer les membres du groupe local Administrators.",
                "Vérifier manuellement les membres du groupe Administrateurs dans lusrmgr.msc."));
        }

        var item = count.Value <= MaxRecommendedMembers
            ? new AuditItem(
                Id,
                "Membres du groupe Administrateurs",
                AuditStatus.Pass,
                Severity.Info,
                $"Le groupe local Administrators compte {count.Value} membre(s) (seuil : {MaxRecommendedMembers} maximum).",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Membres du groupe Administrateurs",
                AuditStatus.Warn,
                Severity.Low,
                $"Le groupe local Administrators comporte {count.Value} membres (recommandé : {MaxRecommendedMembers} ou moins).",
                "Retirer les comptes superflus du groupe Administrateurs et n'utiliser des droits administrateur qu'au besoin.");

        return Task.FromResult(item);
    }
}
