using JArvIs.Core.Bus;

namespace JArvIs.Service.Workers;

/// <summary>Jour 1 : lit les incidents et journalise. Le moteur de décision se branche au Jour 2.</summary>
public sealed class DecisionWorker : BackgroundService
{
    private readonly EventBus _bus;
    private readonly ILogger<DecisionWorker> _logger;

    public DecisionWorker(EventBus bus, ILogger<DecisionWorker> logger)
    {
        _bus = bus;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var incident in _bus.Incidents.Reader.ReadAllAsync(stoppingToken))
                _logger.LogInformation("Incident {IncidentId} reçu ({Findings} findings)",
                    incident.Id, incident.FindingIds.Count);
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }
}