namespace JArvIs.Service.Workers;

/// <summary>Jour 1 : cadence horaire en place. La purge, la rotation des logs et l'audit D08 s'y branchent ensuite.</summary>
public sealed class MaintenanceWorker : BackgroundService
{
    private readonly ILogger<MaintenanceWorker> _logger;

    public MaintenanceWorker(ILogger<MaintenanceWorker> logger) => _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                _logger.LogInformation("Maintenance horaire : purge et rotation des logs à brancher");
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }
}