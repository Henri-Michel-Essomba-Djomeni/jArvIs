using JArvIs.Core.Models;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Detection.D08.Checks;

/// <summary>Contrôle D08-DEFENDER : vérifie la protection temps réel et la fraîcheur des signatures Microsoft Defender.</summary>
public sealed class DefenderCheck : IAuditCheck
{
    internal const string WmiNamespace = @"root\Microsoft\Windows\Defender";
    internal const string WqlQuery = "SELECT RealTimeProtectionEnabled, AntivirusSignatureLastUpdated FROM MSFT_MpComputerStatus";
    private static readonly TimeSpan MaxSignatureAge = TimeSpan.FromDays(7);

    private readonly IWmiReader _wmi;
    private readonly TimeProvider _timeProvider;

    public DefenderCheck(IWmiReader wmi)
        : this(wmi, TimeProvider.System)
    {
    }

    internal DefenderCheck(IWmiReader wmi, TimeProvider timeProvider)
    {
        _wmi = wmi;
        _timeProvider = timeProvider;
    }

    public string Id => "D08-DEFENDER";

    public Task<AuditItem> RunAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var rows = _wmi.Query(WmiNamespace, WqlQuery);
        if (rows is null || rows.Count == 0)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Microsoft Defender Antivirus",
                AuditStatus.Unknown,
                Severity.Info,
                "Classe WMI Microsoft Defender absente (un autre antivirus tiers est peut-être utilisé).",
                "Vérifier qu'une solution antivirus active et à jour protège le poste."));
        }

        var row = rows[0];
        if (!row.TryGetValue("RealTimeProtectionEnabled", out var rtRaw) ||
            !SourceValueConverter.TryToBoolean(rtRaw, out var realTimeEnabled))
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Microsoft Defender Antivirus",
                AuditStatus.Unknown,
                Severity.Info,
                "L'état de la protection en temps réel de Microsoft Defender n'a pas pu être lu.",
                "Vérifier l'état de Microsoft Defender dans Sécurité Windows."));
        }

        if (!realTimeEnabled)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Microsoft Defender Antivirus",
                AuditStatus.Fail,
                Severity.High,
                "La protection en temps réel de Microsoft Defender est désactivée.",
                "Réactiver immédiatement la protection en temps réel dans Sécurité Windows > Protection contre les virus et menaces."));
        }

        if (!row.TryGetValue("AntivirusSignatureLastUpdated", out var sigRaw) ||
            !SourceValueConverter.TryParseUtcDate(sigRaw, out var updatedUtc))
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Microsoft Defender Antivirus",
                AuditStatus.Unknown,
                Severity.Info,
                "Protection en temps réel active, mais date des signatures antivirus illisible.",
                "Forcer une vérification des mises à jour des définitions dans Sécurité Windows."));
        }

        var age = _timeProvider.GetUtcNow().UtcDateTime - updatedUtc;
        if (age >= MaxSignatureAge)
        {
            return Task.FromResult(new AuditItem(
                Id,
                "Microsoft Defender Antivirus",
                AuditStatus.Warn,
                Severity.Medium,
                $"Les signatures antivirus Microsoft Defender datent du {updatedUtc:yyyy-MM-dd} (plus de 7 jours).",
                "Mettre à jour les définitions antivirus via Sécurité Windows ou Windows Update."));
        }

        return Task.FromResult(new AuditItem(
            Id,
            "Microsoft Defender Antivirus",
            AuditStatus.Pass,
            Severity.Info,
            $"Protection en temps réel active et signatures à jour (mises à jour le {updatedUtc:yyyy-MM-dd}).",
            "Aucune action requise."));
    }
}
