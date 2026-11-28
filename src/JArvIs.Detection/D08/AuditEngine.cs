using System.Text.Json;
using System.Text.Json.Serialization;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D08;

/// <summary>Exécute séquentiellement les contrôles d'audit système et enregistre le rapport.</summary>
public sealed class AuditEngine
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions ReportJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly IEnumerable<IAuditCheck> _checks;
    private readonly JArvIsPaths _paths;
    private readonly ILogger<AuditEngine> _logger;
    private readonly TimeSpan _timeout;
    private readonly TimeProvider _timeProvider;
    private volatile AuditReport? _lastReport;

    public AuditEngine(
        IEnumerable<IAuditCheck> checks,
        JArvIsPaths paths,
        ILogger<AuditEngine> logger)
        : this(checks, paths, logger, DefaultTimeout, TimeProvider.System)
    {
    }

    internal AuditEngine(
        IEnumerable<IAuditCheck> checks,
        JArvIsPaths paths,
        ILogger<AuditEngine> logger,
        TimeSpan timeout,
        TimeProvider? timeProvider = null)
    {
        _checks = checks;
        _paths = paths;
        _logger = logger;
        _timeout = timeout;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Dernier rapport d'audit produit en mémoire (lecture sûre entre threads).</summary>
    public AuditReport? LastReport => _lastReport;

    public async Task<AuditReport> RunAsync(CancellationToken ct = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_timeout);
        var linkedCt = timeoutCts.Token;

        var items = new List<AuditItem>();

        foreach (var check in _checks)
        {
            ct.ThrowIfCancellationRequested();

            if (linkedCt.IsCancellationRequested)
            {
                items.Add(TimeoutItem(check.Id));
                continue;
            }

            try
            {
                var item = await check.RunAsync(linkedCt).WaitAsync(linkedCt).ConfigureAwait(false);
                items.Add(item);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (linkedCt.IsCancellationRequested)
            {
                items.Add(TimeoutItem(check.Id));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Erreur lors de l'exécution du contrôle {CheckId}.", check.Id);
                items.Add(new AuditItem(
                    check.Id,
                    check.Id,
                    AuditStatus.Unknown,
                    Severity.Info,
                    $"Erreur lors de l'exécution du contrôle : {ex.Message}",
                    "Consulter les journaux du service pour identifier la cause de l'échec."));
            }
        }

        var report = new AuditReport(_timeProvider.GetUtcNow().ToUniversalTime(), items);
        _lastReport = report;

        await TryPersistReportAsync(report, ct).ConfigureAwait(false);

        return report;
    }

    private async Task TryPersistReportAsync(AuditReport report, CancellationToken ct)
    {
        try
        {
            var logsDir = _paths.Logs;
            Directory.CreateDirectory(logsDir);

            var fileName = $"audit-{report.GeneratedAt:yyyyMMdd-HHmmss}.json";
            var filePath = Path.Combine(logsDir, fileName);
            var json = JsonSerializer.Serialize(report, ReportJsonOptions);

            await File.WriteAllTextAsync(filePath, json, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Impossible d'écrire le rapport d'audit JSON dans {LogsDir}.", _paths.Logs);
        }
    }

    private static AuditItem TimeoutItem(string checkId) => new(
        checkId,
        checkId,
        AuditStatus.Unknown,
        Severity.Info,
        "Contrôle non exécuté : délai maximal d'audit dépassé.",
        "Relancer un audit complet afin d'obtenir le résultat de ce contrôle.");
}
