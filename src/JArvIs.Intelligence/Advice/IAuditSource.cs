namespace JArvIs.Intelligence.Advice;

/// <summary>Source de contrôles d'audit à transformer en conseils de sécurité.</summary>
public interface IAuditSource
{
    /// <summary>Retourne les contrôles en échec puis en avertissement, triés par gravité décroissante.</summary>
    Task<IReadOnlyList<AdviceCandidate>> GetCandidatesAsync(CancellationToken ct);
}
