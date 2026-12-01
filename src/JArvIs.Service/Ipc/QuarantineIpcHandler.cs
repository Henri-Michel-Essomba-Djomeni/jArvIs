using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Service.Ipc;

/// <summary>GetQuarantine (tous) et RestoreQuarantine (administrateur) : la restauration passe par le Responder.</summary>
public sealed class QuarantineIpcHandler : IIpcHandler
{
    private static readonly string[] Types = { "GetQuarantine", "RestoreQuarantine" };

    private readonly IQuarantineRepository _quarantine;
    private readonly IResponder _responder;

    public QuarantineIpcHandler(IQuarantineRepository quarantine, IResponder responder)
    {
        _quarantine = quarantine;
        _responder = responder;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => messageType == "RestoreQuarantine";

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        switch (messageType)
        {
            case "GetQuarantine":
                var listRequest = IpcPayload.Read(payload, new GetQuarantineRequest(null));
                var items = await _quarantine.ListAsync(listRequest.IncludeRestored ?? false, ct);
                return items.Select(i => new QuarantineItem(i.Id, i.OriginalPath, i.Sha256, i.QuarantinedAt, i.RestoredAt)).ToList();

            case "RestoreQuarantine":
                var id = IpcPayload.Require<RestoreQuarantineRequest>(payload).Id;
                var record = await _quarantine.GetAsync(id, ct);
                if (record is null)
                    return new ActionResult(Guid.NewGuid(), false, "entrée de quarantaine introuvable", false);

                return await _responder.ExecuteAsync(new ResponseRequest(record.IncidentId ?? Guid.Empty,
                    ActionKind.Restore, id.ToString(), "Restauration demandée par l'utilisateur", true), ct);

            default:
                throw new NotSupportedException($"Message non géré : {messageType}");
        }
    }
}