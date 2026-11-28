using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D08;

/// <summary>Détecteur D08 — Déclenche l'audit système sur événement AuditRequested.</summary>
public sealed class AuditDetector : IDetector
{
    private const double FailConfidence = 1.0;
    private const double WarnConfidence = 0.5;
    private const string AuditRequestedKind = "AuditRequested";

    private readonly AuditEngine _engine;
    private readonly ILogger<AuditDetector> _logger;

    public AuditDetector(AuditEngine engine, ILogger<AuditDetector> logger)
    {
        _engine = engine;
        _logger = logger;
    }

    public string Name => "Audit de vulnérabilités";
    public string ModuleCode => "D08";

    public bool Handles(SecurityEvent securityEvent) =>
        string.Equals(securityEvent.Kind, AuditRequestedKind, StringComparison.Ordinal);

    public async Task<IReadOnlyList<Finding>> AnalyzeAsync(SecurityEvent securityEvent, CancellationToken ct)
    {
        try
        {
            var report = await _engine.RunAsync(ct).ConfigureAwait(false);
            var findings = new List<Finding>();

            foreach (var item in report.Items)
            {
                if (item.Status is not (AuditStatus.Fail or AuditStatus.Warn))
                    continue;

                var confidence = item.Status == AuditStatus.Fail ? FailConfidence : WarnConfidence;
                findings.Add(new Finding(
                    Guid.NewGuid(),
                    securityEvent.Id,
                    item.Id,
                    item.Severity,
                    confidence,
                    $"Audit {item.Id} ({item.Title}) : {item.Detail}"));
            }

            return findings;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur inattendue dans le détecteur D08 pour l'événement {EventId}.", securityEvent.Id);
            return [];
        }
    }
}
