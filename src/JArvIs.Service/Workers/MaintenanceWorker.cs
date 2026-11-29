using JArvIs.Core.Storage;

namespace JArvIs.Service.Workers;

/// <summary>Purge de la base (30 jours) au démarrage puis toutes les heures. Rotation des logs et audit D08 : à brancher.</summary>
public sealed class MaintenanceWorker : BackgroundService
{
    private readonly IMaintenanceRepository _maintenance;
    private readonly TimeProvider _time;
    private readonly ILogger<MaintenanceWorker> _logger;

    public MaintenanceWorker(IMaintenanceRepository maintenance, TimeProvider time, ILogger<MaintenanceWorker> logger)
    {
        _maintenance = maintenance;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        try
        {
            do
            {
                await RunHourlyAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }

    private async Task RunHourlyAsync(CancellationToken ct)
    {
        try
        {
            var result = await _maintenance.PurgeAsync(_time.GetUtcNow(), ct);
            if (result.JournalRows + result.EventRows + result.IncidentRows > 0)
                _logger.LogInformation("Purge : {Journal} lignes de journal, {Events} événements, {Incidents} incidents clos supprimés",
                    result.JournalRows, result.EventRows, result.IncidentRows);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Échec de la purge de la base");
        }
    }
}