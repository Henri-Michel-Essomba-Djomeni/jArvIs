using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Service.Workers;

/// <summary>
/// Chaque heure (et au démarrage) : purge de la base (30 jours) et levée des blocages réseau de plus de 24 h.
/// Rotation des logs et audit D08 quotidien : à brancher.
/// </summary>
public sealed class MaintenanceWorker : BackgroundService
{
    private static readonly TimeSpan FirewallRuleLifetime = TimeSpan.FromHours(24);

    private readonly IMaintenanceRepository _maintenance;
    private readonly IActionRepository _actions;
    private readonly IResponder _responder;
    private readonly TimeProvider _time;
    private readonly ILogger<MaintenanceWorker> _logger;

    public MaintenanceWorker(IMaintenanceRepository maintenance, IActionRepository actions, IResponder responder,
        TimeProvider time, ILogger<MaintenanceWorker> logger)
    {
        _maintenance = maintenance;
        _actions = actions;
        _responder = responder;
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
                await PurgeDatabaseAsync(stoppingToken);
                await ExpireFirewallRulesAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }

    private async Task PurgeDatabaseAsync(CancellationToken ct)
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

    private async Task ExpireFirewallRulesAsync(CancellationToken ct)
    {
        try
        {
            var cutoff = _time.GetUtcNow() - FirewallRuleLifetime;
            foreach (var action in await _actions.ListUndoableAsync(ActionKind.BlockConnection, cutoff, ct))
            {
                var result = await _responder.UndoAsync(action.Id, ct);
                if (result.Success)
                    _logger.LogInformation("Blocage de {Target} levé après 24 h", action.Target);
                else
                    _logger.LogWarning("Blocage de {Target} non levé : {Message}", action.Target, result.Message);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Échec de l'expiration des règles pare-feu");
        }
    }
}