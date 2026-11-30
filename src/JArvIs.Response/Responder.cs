using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response.Safety;
using Microsoft.Extensions.Logging;

namespace JArvIs.Response;

/// <summary>Déroulé du 11.3 : module actif, préconditions, exécution, enregistrement et journal.</summary>
public sealed class Responder : IResponder
{
    private const string ModuleCode = "D10";

    private readonly Dictionary<ActionKind, IActionHandler> _handlers = new();
    private readonly PreconditionChecker _checker;
    private readonly IActionRepository _actions;
    private readonly IJournal _journal;
    private readonly IModuleSwitch _modules;
    private readonly ActionCooldown _cooldown;
    private readonly TimeProvider _time;
    private readonly ILogger<Responder> _logger;

    public Responder(IEnumerable<IActionHandler> handlers, PreconditionChecker checker, IActionRepository actions,
        IJournal journal, IModuleSwitch modules, ActionCooldown cooldown, TimeProvider time, ILogger<Responder> logger)
    {
        foreach (var handler in handlers)
            foreach (var kind in handler.Kinds)
                _handlers[kind] = handler;

        _checker = checker;
        _actions = actions;
        _journal = journal;
        _modules = modules;
        _cooldown = cooldown;
        _time = time;
        _logger = logger;
    }

    public async Task<ActionResult> ExecuteAsync(ResponseRequest request, CancellationToken ct)
    {
        var actionId = Guid.NewGuid();

        if (!_modules.IsEnabled(ModuleCode))
            return new ActionResult(actionId, false, "module désactivé", false);

        if (!_handlers.TryGetValue(request.Kind, out var handler))
            return new ActionResult(actionId, false, $"action non prise en charge : {request.Kind}", false);

        var check = _checker.Check(request);
        if (!check.Allowed)
        {
            await JournalAsync("Warning", $"Action {request.Kind} refusée sur {request.Target} : {check.Reason}",
                request.IncidentId, ct);
            return new ActionResult(actionId, false, check.Reason!, false);
        }

        HandlerResult outcome;
        try
        {
            outcome = await handler.ExecuteAsync(actionId, request, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur inattendue pendant {Kind} sur {Target}", request.Kind, request.Target);
            outcome = HandlerResult.Failed($"erreur inattendue : {ex.Message}");
        }

        // L'action a eu lieu (ou a échoué) : on la consigne, sans que la base puisse faire perdre le résultat.
        try
        {
            await _actions.AddAsync(new ActionRecord(actionId, request.IncidentId, request.Kind, request.Target,
                _time.GetUtcNow(), null, outcome.Success, outcome.Message, outcome.UndoDataJson), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Impossible d'enregistrer l'action {ActionId}", actionId);
        }

        if (outcome.Success) _cooldown.Record(request.Kind, request.Target);

        await JournalAsync(outcome.Success ? "Info" : "Warning",
            $"Action {request.Kind} sur {request.Target} : {outcome.Message}. Raison : {request.Reason}",
            request.IncidentId, ct);

        return new ActionResult(actionId, outcome.Success, outcome.Message,
            outcome.Success && outcome.UndoDataJson is not null);
    }

    public async Task<ActionResult> UndoAsync(Guid actionId, CancellationToken ct)
    {
        var action = await _actions.GetAsync(actionId, ct);
        if (action is null) return new ActionResult(actionId, false, "action introuvable", false);
        if (action.UndoneAt is not null) return new ActionResult(actionId, false, "action déjà annulée", false);

        if (!action.Success || action.UndoDataJson is null)
        {
            var message = action.Kind == ActionKind.TerminateProcess
                ? "un processus terminé ne peut pas être relancé par jArvIs"
                : "cette action n'est pas réversible";
            return new ActionResult(actionId, false, message, false);
        }

        if (!_handlers.TryGetValue(action.Kind, out var handler))
            return new ActionResult(actionId, false, $"action non prise en charge : {action.Kind}", false);

        // Le retour arrière reste possible même si le module D10 est désactivé : c'est une protection de l'utilisateur.
        HandlerResult outcome;
        try
        {
            outcome = await handler.UndoAsync(action, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur inattendue pendant l'annulation de {ActionId}", actionId);
            outcome = HandlerResult.Failed($"erreur inattendue : {ex.Message}");
        }

        if (outcome.Success)
            await _actions.MarkUndoneAsync(actionId, _time.GetUtcNow(), ct);

        await JournalAsync(outcome.Success ? "Info" : "Warning",
            $"Annulation de {action.Kind} sur {action.Target} : {outcome.Message}", action.IncidentId, ct);

        return new ActionResult(actionId, outcome.Success, outcome.Message, false);
    }

    private async Task JournalAsync(string level, string message, Guid incidentId, CancellationToken ct)
    {
        try
        {
            await _journal.AppendAsync(new JournalEntry(Guid.NewGuid(), _time.GetUtcNow(), level, "Response",
                message, incidentId, null), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Impossible de journaliser l'action");
        }
    }
}