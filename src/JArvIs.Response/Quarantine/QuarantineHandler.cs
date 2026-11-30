using System.Text.Json;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Response.Quarantine;

public sealed class QuarantineHandler : IActionHandler
{
    private static readonly ActionKind[] Handled = { ActionKind.QuarantineFile, ActionKind.Restore };

    private readonly QuarantineStore _store;

    public QuarantineHandler(QuarantineStore store) => _store = store;

    public IReadOnlyCollection<ActionKind> Kinds => Handled;

    public async Task<HandlerResult> ExecuteAsync(Guid actionId, ResponseRequest request, CancellationToken ct)
    {
        if (request.Kind == ActionKind.Restore)
        {
            if (!Guid.TryParse(request.Target, out var quarantineId))
                return HandlerResult.Failed("identifiant de quarantaine invalide");

            var restored = await _store.RestoreAsync(quarantineId, ct);
            return restored.Success ? HandlerResult.Done(restored.Message, null) : HandlerResult.Failed(restored.Message);
        }

        var result = await _store.IsolateAsync(request.Target, request.IncidentId, ct);
        return result.Success
            ? HandlerResult.Done(result.Message, StorageJson.Serialize(new { quarantineId = result.QuarantineId }))
            : HandlerResult.Failed(result.Message);
    }

    // Retour arrière d'une mise en quarantaine : restauration du fichier.
    public async Task<HandlerResult> UndoAsync(ActionRecord action, CancellationToken ct)
    {
        if (action.Kind != ActionKind.QuarantineFile || action.UndoDataJson is null)
            return HandlerResult.Failed("cette action n'est pas réversible");

        try
        {
            using var document = JsonDocument.Parse(action.UndoDataJson);
            if (!Guid.TryParse(document.RootElement.GetProperty("quarantineId").GetString(), out var quarantineId))
                return HandlerResult.Failed("données de retour arrière invalides");

            var restored = await _store.RestoreAsync(quarantineId, ct);
            return restored.Success ? HandlerResult.Done(restored.Message, null) : HandlerResult.Failed(restored.Message);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return HandlerResult.Failed("données de retour arrière invalides");
        }
    }
}