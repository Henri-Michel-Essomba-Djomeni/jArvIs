using JArvIs.Core.Bus;

namespace JArvIs.Service.Workers;

/// <summary>Jour 1 : lit les findings et journalise. La corrélation arrive au Jour 2.</summary>
public sealed class CorrelationWorker : BackgroundService
{
    private readonly EventBus _bus;
    private readonly ILogger<CorrelationWorker> _logger;

    public CorrelationWorker(EventBus bus, ILogger<CorrelationWorker> logger)
    {
        _bus = bus;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var finding in _bus.Findings.Reader.ReadAllAsync(stoppingToken))
                _logger.LogInformation("Finding {RuleId} ({Severity}, confiance {Confidence:0.00}) : {Summary}",
                    finding.RuleId, finding.Severity, finding.Confidence, finding.Summary);
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }
}