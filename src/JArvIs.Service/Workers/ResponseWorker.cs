using JArvIs.Core.Bus;
using JArvIs.Service.Orchestration;

namespace JArvIs.Service.Workers;

/// <summary>Lit les décisions et les confie à l'orchestrateur de réponse (11.7).</summary>
public sealed class ResponseWorker : BackgroundService
{
    private readonly EventBus _bus;
    private readonly ResponseOrchestrator _orchestrator;
    private readonly ILogger<ResponseWorker> _logger;

    public ResponseWorker(EventBus bus, ResponseOrchestrator orchestrator, ILogger<ResponseWorker> logger)
    {
        _bus = bus;
        _orchestrator = orchestrator;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var result in _bus.Decisions.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await _orchestrator.HandleDecisionAsync(result, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Une décision en échec ne doit pas bloquer les suivantes.
                    _logger.LogError(ex, "Échec de la réponse pour l'incident {IncidentId}", result.Incident.Id);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }
}
