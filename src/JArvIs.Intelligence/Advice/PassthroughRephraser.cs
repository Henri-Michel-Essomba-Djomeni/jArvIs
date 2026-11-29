namespace JArvIs.Intelligence.Advice;

/// <summary>Implémentation par défaut qui n'appelle aucun LLM et renvoie null pour garder le texte de repli.</summary>
public sealed class PassthroughRephraser : IAdviceRephraser
{
    public Task<string?> RephraseAsync(AdviceCandidate candidate, CancellationToken ct) =>
        Task.FromResult<string?>(null);
}
