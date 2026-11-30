using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Response.Safety;

namespace JArvIs.Response.Processes;

/// <summary>SuspendProcess (réversible par reprise) et TerminateProcess (non réversible).</summary>
public sealed class ProcessHandler : IActionHandler
{
    private static readonly ActionKind[] Handled = { ActionKind.SuspendProcess, ActionKind.TerminateProcess };

    private readonly ProcessController _controller;

    public ProcessHandler(ProcessController controller) => _controller = controller;

    public IReadOnlyCollection<ActionKind> Kinds => Handled;

    public Task<HandlerResult> ExecuteAsync(Guid actionId, ResponseRequest request, CancellationToken ct)
    {
        // Sans date de démarrage, rien ne protège d'un PID réutilisé : on refuse.
        if (!ProcessTarget.TryParse(request.Target, out var pid, out var start) || start is null)
            return Task.FromResult(HandlerResult.Failed("cible de processus incomplète : pid et date de démarrage requis"));

        switch (request.Kind)
        {
            case ActionKind.SuspendProcess:
                var suspended = _controller.Suspend(pid, start.Value);
                return Task.FromResult(suspended.Success
                    ? HandlerResult.Done($"Processus {pid} suspendu", StorageJson.Serialize(new { target = request.Target }))
                    : HandlerResult.Failed(suspended.Message));

            case ActionKind.TerminateProcess:
                var terminated = _controller.Terminate(pid, start.Value);
                return Task.FromResult(terminated.Success
                    ? HandlerResult.Done($"Processus {pid} arrêté", null)   // pas de données de retour : non réversible
                    : HandlerResult.Failed(terminated.Message));

            default:
                return Task.FromResult(HandlerResult.Failed($"action non prise en charge : {request.Kind}"));
        }
    }

    // Retour arrière d'une suspension : reprise du processus.
    public Task<HandlerResult> UndoAsync(ActionRecord action, CancellationToken ct)
    {
        if (action.Kind != ActionKind.SuspendProcess)
            return Task.FromResult(HandlerResult.Failed("cette action n'est pas réversible"));

        if (!ProcessTarget.TryParse(action.Target, out var pid, out var start) || start is null)
            return Task.FromResult(HandlerResult.Failed("cible de processus incomplète : reprise impossible"));

        var resumed = _controller.Resume(pid, start.Value);
        return Task.FromResult(resumed.Success
            ? HandlerResult.Done($"Reprise : {resumed.Message}", null)
            : HandlerResult.Failed(resumed.Message));
    }
}