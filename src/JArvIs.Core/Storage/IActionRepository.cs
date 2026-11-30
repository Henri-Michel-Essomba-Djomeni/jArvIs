using JArvIs.Core.Models;

namespace JArvIs.Core.Storage;


public interface IActionRepository
{
    Task AddAsync(ActionRecord action, CancellationToken ct);
    Task<ActionRecord?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Renseigne undone_at ; faux si l'action n'existe pas ou a déjà été annulée.</summary>
    Task<bool> MarkUndoneAsync(Guid id, DateTimeOffset undoneAt, CancellationToken ct);

    Task<IReadOnlyList<ActionRecord>> ListForIncidentAsync(Guid incidentId, CancellationToken ct);
    /// <summary>Actions réussies, réversibles et pas encore annulées, exécutées avant une date (expiration des règles pare-feu).</summary>
    Task<IReadOnlyList<ActionRecord>> ListUndoableAsync(ActionKind kind, DateTimeOffset executedBefore, CancellationToken ct);
}