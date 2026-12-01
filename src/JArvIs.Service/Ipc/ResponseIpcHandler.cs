using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Service.Orchestration;

namespace JArvIs.Service.Ipc;

/// <summary>UserDecision (administrateur) : l'orchestrateur exécute avec confirmation ou refuse.</summary>
public sealed class ResponseIpcHandler : IIpcHandler
{
    private static readonly string[] Types = { "UserDecision" };

    private readonly ResponseOrchestrator _orchestrator;

    public ResponseIpcHandler(ResponseOrchestrator orchestrator) => _orchestrator = orchestrator;

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => true;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        if (messageType != "UserDecision")
            throw new NotSupportedException($"Message non géré : {messageType}");

        var request = IpcPayload.Require<UserDecisionRequest>(payload);
        IReadOnlyList<ActionResult> results = await _orchestrator.HandleUserDecisionAsync(request, ct);
        return results;
    }
}
