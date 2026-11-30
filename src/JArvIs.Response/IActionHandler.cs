using JArvIs.Core.Models;
using JArvIs.Core.Storage;

namespace JArvIs.Response;

/// <summary>Exécute (et annule) un ou plusieurs types d'action. Le Responder les aiguille par ActionKind.</summary>
public interface IActionHandler
{
    IReadOnlyCollection<ActionKind> Kinds { get; }

    /// <summary>actionId est l'identifiant de la ligne actions que le Responder va écrire (nom de la règle pare-feu, par exemple).</summary>
    Task<HandlerResult> ExecuteAsync(Guid actionId, ResponseRequest request, CancellationToken ct);

    Task<HandlerResult> UndoAsync(ActionRecord action, CancellationToken ct);
}