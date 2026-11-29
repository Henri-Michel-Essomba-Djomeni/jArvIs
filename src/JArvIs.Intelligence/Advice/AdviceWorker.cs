using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Advice;

/// <summary>
/// Boucle périodique préparant le prochain conseil sans effet de bord sur le système.
/// Remarque : Microsoft.Extensions.Hosting.Abstractions (BackgroundService) n'est pas référencé
/// par JArvIs.Intelligence ; ce composant expose RunAsync(CancellationToken) pour être appelé
/// depuis un mince hébergeur BackgroundService dans JArvIs.Service (ou après ajout du paquet Hosting).
/// </summary>
public sealed class AdviceWorker
{
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(15);

    private readonly AdviceService _adviceService;
    private readonly ILogger<AdviceWorker> _logger;
    private readonly TimeSpan _interval;
    private readonly TimeProvider _timeProvider;

    public AdviceWorker(
        AdviceService adviceService,
        ILogger<AdviceWorker> logger,
        TimeSpan? interval = null,
        TimeProvider? timeProvider = null)
    {
        _adviceService = adviceService;
        _logger = logger;
        _interval = interval ?? DefaultInterval;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Effectue une première sélection au démarrage puis déclenche périodiquement la sélection
    /// jusqu'à l'annulation.
    /// </summary>
    public async Task RunAsync(CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
            return;

        using var timer = new PeriodicTimer(_interval, _timeProvider);
        try
        {
            await TickAsync(ct).ConfigureAwait(false);

            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                await TickAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Arrêt normal.
        }
    }

    /// <summary>Exécute un cycle unique de préparation de conseil.</summary>
    public async Task TickAsync(CancellationToken ct)
    {
        try
        {
            await _adviceService.GetAdviceAsync(onUiLaunch: false, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D11 : erreur dans AdviceWorker lors de la sélection périodique.");
        }
    }
}
