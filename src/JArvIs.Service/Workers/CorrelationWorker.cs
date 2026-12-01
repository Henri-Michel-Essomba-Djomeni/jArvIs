using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Service.Workers;

/// <summary>Lit les findings, les corrèle en incidents (13.5) et publie les incidents pour la décision.</summary>
public sealed class CorrelationWorker : BackgroundService
{
    private readonly EventBus _bus;
    private readonly RecentEvents _recent;
    private readonly ICorrelator _correlator;
    private readonly IIncidentRepository _incidents;
    private readonly ILogger<CorrelationWorker> _logger;
    private readonly HashSet<Guid> _knownIncidentIds = new();

    public CorrelationWorker(EventBus bus, RecentEvents recent, ICorrelator correlator,
        IIncidentRepository incidents, ILogger<CorrelationWorker> logger)
    {
        _bus = bus;
        _recent = recent;
        _correlator = correlator;
        _incidents = incidents;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var finding in _bus.Findings.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await HandleFindingAsync(finding, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Échec de la corrélation pour le finding {FindingId}", finding.Id);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }

    private async Task HandleFindingAsync(Finding finding, CancellationToken ct)
    {
        SecurityEvent? triggeringEvent = _recent.TryGet(finding.EventId, out var found) ? found : null;
        var incident = _correlator.Correlate(finding, triggeringEvent);

        if (incident is not null && _knownIncidentIds.Add(incident.Id))
        {
            var existing = await _incidents.GetAsync(incident.Id, ct);
            if (existing is null)
                await _incidents.UpsertAsync(incident, 0, IncidentStatus.Open, null, ct);
        }

        if (triggeringEvent is not null)
            await _incidents.AddEventAsync(triggeringEvent, ct);

        await _incidents.AddFindingAsync(finding, incident?.Id, ct);

        if (incident is not null)
            await _bus.Incidents.Writer.WriteAsync(incident, ct);
    }
}