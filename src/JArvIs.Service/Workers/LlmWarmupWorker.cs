using JArvIs.Intelligence.Explanation;

namespace JArvIs.Service.Workers;

/// <summary>
/// Au démarrage du service, charge le modèle local en mémoire (dossier v1.1, 24.4 bis) avec une requête vide
/// et le délai de préchauffage. Sans cela, la première réponse dépasserait le délai normal et déclencherait le repli.
/// S'exécute en arrière-plan : le démarrage du service n'attend pas le modèle.
/// </summary>
public sealed class LlmWarmupWorker : BackgroundService
{
    private readonly IEnumerable<ILlmWarmup> _warmups;
    private readonly ILogger<LlmWarmupWorker> _logger;

    public LlmWarmupWorker(IEnumerable<ILlmWarmup> warmups, ILogger<LlmWarmupWorker> logger)
    {
        _warmups = warmups;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Rend la main tout de suite : le chargement du modèle peut durer plus d'une minute.
        await Task.Yield();

        foreach (var warmup in _warmups)
        {
            try
            {
                await warmup.WarmupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "D11 : préchauffage ignoré après une erreur.");
            }
        }
    }
}
