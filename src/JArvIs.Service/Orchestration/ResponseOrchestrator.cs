using System.Collections.Concurrent;
using System.Net;
using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response.Safety;
using JArvIs.Service.Ipc;
using DecisionModel = JArvIs.Core.Models.Decision;

namespace JArvIs.Service.Orchestration;

/// <summary>
/// Orchestration du 11.7 : exécute ou fait confirmer les actions d'une décision, tient à jour les
/// confirmations, écrit les preuves et pousse les notifications de l'interface.
/// </summary>
public sealed class ResponseOrchestrator
{
    private const string StateProtected = "Protégé";
    private const string StateAttention = "Attention";
    private const string StateThreat = "Menace";
    private const int ThreatScore = 70;

    private static readonly ActionKind[] ExecutionOrder =
    {
        ActionKind.SuspendProcess, ActionKind.BlockConnection, ActionKind.QuarantineFile, ActionKind.TerminateProcess
    };

    private readonly IResponder _responder;
    private readonly IIncidentRepository _incidents;
    private readonly IPendingConfirmationRepository _pending;
    private readonly IFeedbackRepository _feedback;
    private readonly RecentEvents _recent;
    private readonly IProcessStartTimeProvider _processStarts;
    private readonly IIpcNotifier _notifier;
    private readonly EvidenceWriter _evidence;
    private readonly TimeProvider _time;
    private readonly ILogger<ResponseOrchestrator> _logger;

    // Un incident déjà notifié « ouvert » passe ensuite en « mis à jour ».
    private readonly ConcurrentDictionary<Guid, byte> _seenIncidents = new();
    private readonly SemaphoreSlim _stateLock = new(1, 1);
    private string? _lastState;

    public ResponseOrchestrator(IResponder responder, IIncidentRepository incidents,
        IPendingConfirmationRepository pending, IFeedbackRepository feedback, RecentEvents recent,
        IProcessStartTimeProvider processStarts, IIpcNotifier notifier, EvidenceWriter evidence,
        TimeProvider time, ILogger<ResponseOrchestrator> logger)
    {
        _responder = responder;
        _incidents = incidents;
        _pending = pending;
        _feedback = feedback;
        _recent = recent;
        _processStarts = processStarts;
        _notifier = notifier;
        _evidence = evidence;
        _time = time;
        _logger = logger;
    }

    /// <summary>Traite une décision lue par le ResponseWorker.</summary>
    public async Task HandleDecisionAsync(DecisionResult result, CancellationToken ct)
    {
        var incident = result.Incident;
        var decision = result.Decision;

        // Observation seule : rien à exécuter, rien à notifier.
        if (decision.Actions.All(action => action == ActionKind.Observe)) return;

        string status;
        if (decision.RequiresUserConfirmation)
        {
            await _pending.AddAsync(incident.Id, ct);

            var existing = await _incidents.GetAsync(incident.Id, ct);
            status = existing?.Status is IncidentStatus.Contained or IncidentStatus.Dismissed or IncidentStatus.Closed
                ? existing.Status
                : IncidentStatus.Pending;
            if (existing?.Status != status)
                await _incidents.UpsertAsync(incident, decision.RiskScore, status,
                    StorageJson.Serialize(decision), ct);

            await _notifier.NotifyAsync("ConfirmationRequired", new ConfirmationRequiredNotification(
                incident.Id, decision.RiskScore, decision.Reasoning, ProposedActions(decision)), ct);
        }
        else
        {
            var results = await ExecuteAsync(incident, decision, confirmedByUser: false, includeTerminate: false, ct);
            status = await UpdateAfterExecutionAsync(incident, decision, results, ct);
            await _evidence.WriteAsync(incident.Id, ct);
        }

        await NotifyIncidentAsync(incident, decision.RiskScore, status, ct);
        await RecomputeStatusAsync(ct);
    }

    /// <summary>Répond à UserDecision : exécute avec confirmation, ou refuse et alimente le chapitre 14.</summary>
    public async Task<IReadOnlyList<ActionResult>> HandleUserDecisionAsync(UserDecisionRequest request,
        CancellationToken ct)
    {
        var pending = await _pending.ListPendingAsync(ct);
        if (pending.All(entry => entry.IncidentId != request.IncidentId))
            return new[] { Failure("aucune confirmation en attente pour cet incident") };

        var report = await _incidents.GetReportAsync(request.IncidentId, ct);
        if (report is null)
            return new[] { Failure("incident introuvable") };

        return request.Approved
            ? await ApproveAsync(report, request.TerminateProcess == true, ct)
            : await RefuseAsync(report, ct);
    }

    private async Task<IReadOnlyList<ActionResult>> ApproveAsync(IncidentReport report, bool terminateProcess,
        CancellationToken ct)
    {
        await _pending.SetStatusAsync(report.Incident.Id, ConfirmationStatus.Approved, ct);

        var results = (await ExecuteAsync(report.Incident, report.Decision, confirmedByUser: true,
            includeTerminate: terminateProcess, ct)).ToList();

        if (terminateProcess && report.Incident.SubjectProcessId is null)
        {
            var failure = Failure("aucun processus associé à cet incident : arrêt impossible");
            results.Add(failure);
            await _notifier.NotifyAsync("ActionExecuted",
                new ActionExecutedNotification(report.Incident.Id, failure), ct);
        }

        var status = await UpdateAfterExecutionAsync(report.Incident, report.Decision, results, ct);
        await _evidence.WriteAsync(report.Incident.Id, ct);
        await NotifyIncidentAsync(report.Incident, report.Decision.RiskScore, status, ct);
        await RecomputeStatusAsync(ct);
        return results;
    }

    private async Task<IReadOnlyList<ActionResult>> RefuseAsync(IncidentReport report, CancellationToken ct)
    {
        await _pending.SetStatusAsync(report.Incident.Id, ConfirmationStatus.Refused, ct);
        await _feedback.AddAsync(new FeedbackEntry(Guid.NewGuid(), report.Incident.Id, _time.GetUtcNow(),
            FeedbackVerdict.FalsePositive, "Actions refusées par l'utilisateur"), ct);
        await _incidents.UpsertAsync(report.Incident, report.Decision.RiskScore, IncidentStatus.Dismissed,
            StorageJson.Serialize(report.Decision), ct);

        await NotifyIncidentAsync(report.Incident, report.Decision.RiskScore, IncidentStatus.Dismissed, ct);
        await RecomputeStatusAsync(ct);
        return Array.Empty<ActionResult>();
    }

    private async Task<string> UpdateAfterExecutionAsync(Incident incident, DecisionModel decision,
        IReadOnlyList<ActionResult> results, CancellationToken ct)
    {
        var existing = await _incidents.GetAsync(incident.Id, ct);
        var alreadyClosed = existing?.Status is IncidentStatus.Dismissed or IncidentStatus.Closed;
        var contained = results.Any(result => result.Success);
        var status = contained && !alreadyClosed
            ? IncidentStatus.Contained
            : existing?.Status ?? IncidentStatus.Open;

        if (contained && !alreadyClosed)
            await _incidents.UpsertAsync(incident, decision.RiskScore, status, StorageJson.Serialize(decision), ct);

        return status;
    }

    private async Task<IReadOnlyList<ActionResult>> ExecuteAsync(Incident incident, DecisionModel decision,
        bool confirmedByUser, bool includeTerminate, CancellationToken ct)
    {
        var results = new List<ActionResult>();
        foreach (var request in BuildRequests(incident, decision, confirmedByUser, includeTerminate))
        {
            var result = await _responder.ExecuteAsync(request, ct);
            results.Add(result);
            await _notifier.NotifyAsync("ActionExecuted", new ActionExecutedNotification(incident.Id, result), ct);
        }

        return results;
    }

    private IReadOnlyList<ResponseRequest> BuildRequests(Incident incident, DecisionModel decision,
        bool confirmedByUser, bool includeTerminate)
    {
        var requests = new List<ResponseRequest>();
        var actions = decision.Actions;
        var reason = decision.Reasoning;

        if (actions.Contains(ActionKind.SuspendProcess) && incident.SubjectProcessId is { } suspendPid)
            requests.Add(Request(incident, ActionKind.SuspendProcess, ProcessTargetFor(suspendPid), reason, confirmedByUser));

        if (actions.Contains(ActionKind.BlockConnection) && incident.SubjectProcessId is { } blockPid)
            foreach (var address in PublicAddresses(incident, blockPid))
                requests.Add(Request(incident, ActionKind.BlockConnection, address, reason, confirmedByUser));

        if (actions.Contains(ActionKind.QuarantineFile) && !string.IsNullOrEmpty(incident.SubjectPath))
            requests.Add(Request(incident, ActionKind.QuarantineFile, incident.SubjectPath, reason, confirmedByUser));

        // TerminateProcess n'est jamais planifiée (10.4) : elle vient seulement de UserDecision.
        var alreadyRequested = actions.Contains(ActionKind.TerminateProcess);
        if (alreadyRequested && incident.SubjectProcessId is { } terminatePid)
            requests.Add(Request(incident, ActionKind.TerminateProcess, ProcessTargetFor(terminatePid), reason, true));

        if (includeTerminate && !alreadyRequested && incident.SubjectProcessId is { } killPid)
            requests.Add(Request(incident, ActionKind.TerminateProcess, ProcessTargetFor(killPid), reason, true));

        return requests;
    }

    private static ResponseRequest Request(Incident incident, ActionKind kind, string target, string reason,
        bool confirmedByUser) => new(incident.Id, kind, target, reason, confirmedByUser);

    private string ProcessTargetFor(int processId) =>
        _processStarts.GetStartTimeUtc(processId) is { } start
            ? ProcessTarget.Format(processId, start)
            : $"pid:{processId}";

    // IP publiques distinctes des ConnectionOpened du processus de l'incident (11.7).
    private IReadOnlyList<string> PublicAddresses(Incident incident, int processId) =>
        _recent.GetMany(incident.EventIds)
            .Where(e => e.Kind == "ConnectionOpened" && e.ProcessId == processId)
            .Select(e => e.Data.TryGetValue("RemoteAddress", out var address) ? address : null)
            .Where(address => address is not null && IPAddress.TryParse(address, out var ip) && NetworkAddress.IsPublic(ip))
            .Select(address => address!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static IReadOnlyList<string> ProposedActions(DecisionModel decision) =>
        decision.Actions
            .Where(action => ExecutionOrder.Contains(action))
            .Distinct()
            .Select(action => action.ToString())
            .ToList();

    private async Task NotifyIncidentAsync(Incident incident, int riskScore, string status, CancellationToken ct)
    {
        var type = _seenIncidents.TryAdd(incident.Id, 0) ? "IncidentOpened" : "IncidentUpdated";
        await _notifier.NotifyAsync(type, new IncidentNotification(incident.Id, riskScore, status), ct);
    }

    /// <summary>
    /// Règle validée : aucun incident actif = Protégé ; au moins un score ≥ 70 = Menace ;
    /// sinon au moins un incident actif (score bas ou confirmation en attente) = Attention.
    /// Notification seulement quand l'état change.
    /// </summary>
    private async Task RecomputeStatusAsync(CancellationToken ct)
    {
        await _stateLock.WaitAsync(ct);
        try
        {
            var records = await _incidents.ListAsync(null, 1000, ct);
            var state = ComputeState(records);
            if (state == _lastState) return;

            _lastState = state;
            await _notifier.NotifyAsync("StatusChanged", new StatusChangedNotification(state), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Impossible de recalculer l'état de sécurité");
        }
        finally
        {
            _stateLock.Release();
        }
    }

    private static string ComputeState(IReadOnlyList<IncidentRecord> records)
    {
        var active = records.Where(record => !IncidentStatus.IsClosed(record.Status)).ToList();
        if (active.Count == 0) return StateProtected;
        return active.Any(record => record.RiskScore >= ThreatScore) ? StateThreat : StateAttention;
    }

    private static ActionResult Failure(string message) =>
        new(Guid.NewGuid(), false, message, false);
}
