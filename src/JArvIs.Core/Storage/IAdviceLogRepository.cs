namespace JArvIs.Core.Storage;

public interface IAdviceLogRepository
{
    /// <summary>Enregistre l'affichage d'un conseil (statut shown) et renvoie l'identifiant du log.</summary>
    Task<Guid> AddAsync(string adviceId, CancellationToken ct);

    /// <summary>Passe un log à read ou ignored (ou shown). Faux si le log n'existe pas.</summary>
    Task<bool> SetStatusAsync(Guid logId, string status, CancellationToken ct);

    /// <summary>Identifiants des conseils ignorés depuis une date : base de la règle des 7 jours (24.7).</summary>
    Task<IReadOnlyList<string>> ListIgnoredSinceAsync(DateTimeOffset since, CancellationToken ct);

    Task<IReadOnlyList<AdviceLogEntry>> ListAsync(DateTimeOffset? since, CancellationToken ct);
}