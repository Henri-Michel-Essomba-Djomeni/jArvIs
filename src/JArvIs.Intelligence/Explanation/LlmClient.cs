using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Orchestrateur de fournisseurs (dossier v1.1, 24.4 bis) : essaie chaque fournisseur disponible
/// dans l'ordre (local, puis en ligne) et renvoie null si aucun ne répond (repli hors-ligne).
/// </summary>
public sealed class LlmClient
{
    private readonly IReadOnlyList<ILlmProvider> _providers;
    private readonly ILogger<LlmClient> _logger;

    public LlmClient(IEnumerable<ILlmProvider> providers, ILogger<LlmClient> logger)
    {
        _providers = providers.OrderBy(p => p.Order).ToList();
        _logger = logger;
    }

    public bool AnyAvailable => _providers.Any(p => p.IsAvailable);

    public bool OnlineAvailable => _providers.Any(p => p.Source == LlmSources.Online && p.IsAvailable);

    public async Task<LlmResult?> CompleteAsync(string systemPrompt, string prompt, CancellationToken ct)
    {
        foreach (var provider in _providers)
        {
            if (!provider.IsAvailable) continue;

            try
            {
                var text = await provider.CompleteAsync(systemPrompt, prompt, ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(text)) return new LlmResult(text.Trim(), provider.Source);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "D11 : le fournisseur {Source} a échoué, essai du suivant.", provider.Source);
            }
        }

        return null;
    }
}
