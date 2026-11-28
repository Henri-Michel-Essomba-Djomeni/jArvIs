using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-UPDATES : vérifie que la dernière mise à jour Windows a moins de 60 jours.</summary>
public sealed class UpdatesCheck : IAuditCheck
{
    internal const string WmiNamespace = @"root\CIMV2";
    internal const string WqlQuery = "SELECT InstalledOn FROM Win32_QuickFixEngineering";
    private static readonly TimeSpan MaxUpdateAge = TimeSpan.FromDays(60);

    private readonly IWmiReader _wmi;
    private readonly TimeProvider _timeProvider;

    public UpdatesCheck(IWmiReader wmi)
        : this(wmi, TimeProvider.System)
    {
    }

    internal UpdatesCheck(IWmiReader wmi, TimeProvider timeProvider)
    {
        _wmi = wmi;
        _timeProvider = timeProvider;
    }

    public string Id => "D08-UPDATES";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rows = _wmi.Query(WmiNamespace, WqlQuery);
        if (rows is null || rows.Count == 0)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Mises à jour Windows",
                AuditStatus.Unknown,
                Severity.Info,
                "Aucun correctif Windows recensé via WMI (Win32_QuickFixEngineering).",
                "Vérifier l'historique des mises à jour dans Paramètres > Windows Update."));
        }

        DateTime? mostRecent = null;
        foreach (var row in rows)
        {
            if (row.TryGetValue("InstalledOn", out var raw) &&
                SourceValueConverter.TryParseUtcDate(raw, out var parsed) &&
                (mostRecent is null || parsed > mostRecent.Value))
            {
                mostRecent = parsed;
            }
        }

        if (mostRecent is null)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Mises à jour Windows",
                AuditStatus.Unknown,
                Severity.Info,
                "Aucune date d'installation de mise à jour lisible dans Win32_QuickFixEngineering.",
                "Vérifier les mises à jour disponibles dans Paramètres > Windows Update."));
        }

        var age = _timeProvider.GetUtcNow().UtcDateTime - mostRecent.Value;
        var days = Math.Max(0, (int)age.TotalDays);
        var item = age < MaxUpdateAge
            ? new AuditItem(
                Id,
                "Mises à jour Windows",
                AuditStatus.Pass,
                Severity.Info,
                $"Dernière mise à jour installée le {mostRecent.Value:yyyy-MM-dd} (il y a {days} jour(s)).",
                "Aucune action requise.")
            : new AuditItem(
                Id,
                "Mises à jour Windows",
                AuditStatus.Warn,
                Severity.Medium,
                $"Dernière mise à jour installée le {mostRecent.Value:yyyy-MM-dd} (il y a {days} jour(s), seuil : 60 jours).",
                "Rechercher et installer les dernières mises à jour de sécurité dans Paramètres > Windows Update.");

        return Task.FromResult(item);
    }
}
