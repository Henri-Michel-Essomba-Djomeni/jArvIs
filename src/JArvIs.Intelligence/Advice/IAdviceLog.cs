namespace JArvIs.Intelligence.Advice;

/// <summary>Journal des conseils présentés à l'utilisateur et de leur statut.</summary>
public interface IAdviceLog
{
    /// <summary>Enregistre l'état d'un conseil à la date UTC donnée.</summary>
    Task RecordAsync(string adviceId, DateTimeOffset timestampUtc, AdviceStatus status, CancellationToken ct);

    /// <summary>Retourne la dernière entrée connue pour cet identifiant, ou null.</summary>
    Task<AdviceLogEntry?> GetLatestAsync(string adviceId, CancellationToken ct);
}
