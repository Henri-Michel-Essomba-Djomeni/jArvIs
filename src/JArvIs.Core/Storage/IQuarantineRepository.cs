namespace JArvIs.Core.Storage;

public interface IQuarantineRepository
{
    Task AddAsync(QuarantineRecord record, CancellationToken ct);
    Task<QuarantineRecord?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Du plus récent au plus ancien ; les fichiers restaurés ne sont inclus que sur demande.</summary>
    Task<IReadOnlyList<QuarantineRecord>> ListAsync(bool includeRestored, CancellationToken ct);

    /// <summary>Faux si l'entrée n'existe pas ou a déjà été restaurée.</summary>
    Task<bool> MarkRestoredAsync(Guid id, DateTimeOffset restoredAt, CancellationToken ct);
}