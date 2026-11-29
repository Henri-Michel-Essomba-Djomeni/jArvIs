namespace JArvIs.Intelligence.Advice;

/// <summary>
/// Reformule éventuellement le texte d'un conseil sur un ton amical.
/// Contrat : reçoit uniquement le texte du conseil, jamais de fichier, chemin ou nom d'utilisateur.
/// </summary>
public interface IAdviceRephraser
{
    /// <summary>Retourne le texte reformulé ou null pour utiliser le texte de repli.</summary>
    Task<string?> RephraseAsync(AdviceCandidate candidate, CancellationToken ct);
}
