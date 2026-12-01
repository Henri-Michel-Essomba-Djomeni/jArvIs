namespace JArvIs.Core.Storage;

public interface IRecoveryRepository
{
    /// <summary>L'enrôlement, ou null si personne n'est enrôlé.</summary>
    Task<RecoverySecret?> GetSecretAsync(CancellationToken ct);

    /// <summary>Remplace tout l'enrôlement précédent (secret et codes) en une seule transaction. L'historique des tentatives est conservé.</summary>
    Task ReplaceEnrollmentAsync(RecoverySecret secret, IReadOnlyList<(byte[] Hash, byte[] Salt)> codes, CancellationToken ct);

    /// <summary>Remplace seulement les codes de secours (action regenerateCodes).</summary>
    Task ReplaceCodesAsync(IReadOnlyList<(byte[] Hash, byte[] Salt)> codes, CancellationToken ct);

    Task<IReadOnlyList<RecoveryCodeRow>> ListCodesAsync(CancellationToken ct);

    Task<int> CountUnusedCodesAsync(CancellationToken ct);

    /// <summary>Marque un code comme utilisé. Renvoie false s'il l'était déjà : un code ne sert qu'une fois, même si deux demandes arrivent en même temps.</summary>
    Task<bool> TryMarkCodeUsedAsync(long codeId, DateTimeOffset at, CancellationToken ct);

    Task AddAttemptAsync(RecoveryAttempt attempt, CancellationToken ct);

    /// <summary>Les tentatives depuis une date, de la plus ancienne à la plus récente.</summary>
    Task<IReadOnlyList<RecoveryAttempt>> ListAttemptsSinceAsync(DateTimeOffset since, CancellationToken ct);
}