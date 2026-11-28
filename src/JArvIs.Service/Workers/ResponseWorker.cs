using JArvIs.Core.Bus;

namespace JArvIs.Service.Workers;

/// <summary>Jour 1 : lit les décisions et journalise. L'exécution des actions se branche au Jour 2.</summary>
public sealed class ResponseWorker : BackgroundService
{
    private readonly EventBus _bus;
    private readonly ILogger<ResponseWorker> _logger;

    public ResponseWorker(EventBus bus, ILogger<ResponseWorker> logger)
    {
        _bus = bus;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var result in _bus.Decisions.Reader.ReadAllAsync(stoppingToken))
                _logger.LogInformation("Décision pour l'incident {IncidentId} : score {Score}",
                    result.Incident.Id, result.Decision.RiskScore);
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }
}