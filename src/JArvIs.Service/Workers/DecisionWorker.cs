using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Config;

namespace JArvIs.Service.Workers;

/// <summary>Lit les incidents, rassemble leurs findings, décide, enregistre, journalise et publie la décision.</summary>
public sealed class DecisionWorker : BackgroundService
{
    private readonly EventBus _bus;
    private readonly IIncidentRepository _incidents;
    private readonly IDecisionEngine _engine;
    private readonly AutonomyConfigProvider _config;
    private readonly IJournal _journal;
    private readonly TimeProvider _time;
    private readonly ILogger<DecisionWorker> _logger;

    public DecisionWorker(EventBus bus, IIncidentRepository incidents, IDecisionEngine engine,
        AutonomyConfigProvider config, IJournal journal, TimeProvider time, ILogger<DecisionWorker> logger)
    {
        _bus = bus;
        _incidents = incidents;
        _engine = engine;
        _config = config;
        _journal = journal;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var incident in _bus.Incidents.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await DecideAsync(incident, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Un incident en échec ne doit pas bloquer les suivants.
                    _logger.LogError(ex, "Échec de la décision pour l'incident {IncidentId}", incident.Id);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Arrêt normal.
        }
    }

    private async Task DecideAsync(Incident incident, CancellationToken ct)
    {
        // Le CorrelationWorker a déjà enregistré l'incident, ses événements et ses findings (13.5).
        var report = await _incidents.GetReportAsync(incident.Id, ct);
        if (report is null)
        {
            _logger.LogWarning("Incident {IncidentId} introuvable en base : décision ignorée", incident.Id);
            return;
        }

        var decision = _engine.Decide(report.Incident, report.Findings, _config.Get());

        // Un incident déjà traité par l'utilisateur ou par une action garde son statut.
        var existing = await _incidents.GetAsync(incident.Id, ct);
        var status = existing?.Status is IncidentStatus.Contained or IncidentStatus.Dismissed or IncidentStatus.Closed
            ? existing.Status
            : decision.RequiresUserConfirmation ? IncidentStatus.Pending : IncidentStatus.Open;

        var decisionJson = StorageJson.Serialize(decision);
        await _incidents.UpsertAsync(report.Incident, decision.RiskScore, status, decisionJson, ct);

        var level = decision.RiskScore >= 70 || decision.RequiresUserConfirmation ? "Warning" : "Info";
        await _journal.AppendAsync(new JournalEntry(Guid.NewGuid(), _time.GetUtcNow(), level, "Decision",
            $"Incident {incident.Id} : score {decision.RiskScore}, actions [{string.Join(", ", decision.Actions)}]. {decision.Reasoning}",
            incident.Id, decisionJson), ct);

        // Publication en dernier : le ResponseWorker lira une base déjà à jour.
        await _bus.Decisions.Writer.WriteAsync(new DecisionResult(report.Incident, report.Findings, decision), ct);
    }
}