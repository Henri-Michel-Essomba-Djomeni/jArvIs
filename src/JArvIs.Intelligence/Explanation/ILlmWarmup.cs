namespace JArvIs.Intelligence.Explanation;

/// <summary>Un fournisseur qui charge son modèle en mémoire au démarrage du service (24.4 bis, préchauffage).</summary>
public interface ILlmWarmup
{
    /// <summary>Vrai si le modèle est chargé. Ne lève rien, sauf OperationCanceledException à l'arrêt du service.</summary>
    Task<bool> WarmupAsync(CancellationToken ct);
}
