namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Un fournisseur de texte (Ollama local, API en ligne). LlmClient les essaie dans l'ordre de Order.
/// CompleteAsync renvoie null en cas d'échec : le texte produit ne sert qu'à être lu.
/// </summary>
public interface ILlmProvider
{
    /// <summary>Valeur de LlmSources : « local » ou « en ligne ».</summary>
    string Source { get; }

    /// <summary>Plus petit = essayé en premier (local 0, en ligne 1).</summary>
    int Order { get; }

    bool IsAvailable { get; }

    Task<string?> CompleteAsync(string systemPrompt, string prompt, CancellationToken ct);
}
