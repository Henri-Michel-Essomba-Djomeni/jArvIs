namespace JArvIs.Core.Storage;

public interface IPendingConfirmationRepository
{
    /// <summary>Crée la confirmation en statut pending ; ne fait rien si l'incident en a déjà une.</summary>
    Task AddAsync(Guid incidentId, CancellationToken ct);

    Task<IReadOnlyList<PendingConfirmation>> ListPendingAsync(CancellationToken ct);

    /// <summary>Faux si aucune confirmation n'existe pour cet incident.</summary>
    Task<bool> SetStatusAsync(Guid incidentId, string status, CancellationToken ct);
}