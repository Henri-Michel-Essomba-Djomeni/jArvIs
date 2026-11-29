namespace JArvIs.Core.Storage;

public interface IMaintenanceRepository
{
    /// <summary>
    /// Supprime le journal et les événements de plus de 30 jours, et les incidents clos depuis plus de 90 jours
    /// (avec leurs findings, actions et confirmations). « now » est passé en paramètre pour rester testable.
    /// </summary>
    Task<PurgeResult> PurgeAsync(DateTimeOffset now, CancellationToken ct);
}