using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D04;

/// <summary>Capteur D04 : surveille le dossier inbox et publie EmailDropped pour chaque .eml stable.</summary>
public sealed class InboxWatcher : ISensor
{
    private readonly string _inbox;
    private readonly ILogger<InboxWatcher> _logger;
    private readonly TimeSpan _retryDelay;
    private FileSystemWatcher? _watcher;
    private IEventPublisher? _publisher;
    private CancellationToken _ct;

    public string Name => "Boîte de réception e-mail";
    public string ModuleCode => "D04";

    /// <param name="inboxPath">JArvIsPaths.Inbox.</param>
    /// <param name="retryDelay">500 ms par défaut : 3 essais pour attendre que le fichier soit stable.</param>
    public InboxWatcher(string inboxPath, ILogger<InboxWatcher> logger, TimeSpan? retryDelay = null)
    {
        _inbox = inboxPath;
        _logger = logger;
        _retryDelay = retryDelay ?? TimeSpan.FromMilliseconds(500);
    }

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _publisher = publisher;
        _ct = ct;
        Directory.CreateDirectory(_inbox);

        _watcher = new FileSystemWatcher(_inbox, "*.eml")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        _watcher.Created += (_, e) => OnFile(e.FullPath);
        _watcher.Renamed += (_, e) => OnFile(e.FullPath);
        _watcher.EnableRaisingEvents = true;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct)
    {
        _watcher?.Dispose();
        _watcher = null;
        return Task.CompletedTask;
    }

    private void OnFile(string path)
    {
        if (!path.EndsWith(".eml", StringComparison.OrdinalIgnoreCase)) return;
        _ = Task.Run(() => PublishWhenStableAsync(path));
    }

    private async Task PublishWhenStableAsync(string path)
    {
        try
        {
            if (!await WaitUntilStableAsync(path).ConfigureAwait(false))
            {
                _logger.LogWarning("E-mail {Chemin} ignoré : le fichier n'est jamais devenu lisible.", path);
                return;
            }

            await _publisher!.PublishAsync(new SecurityEvent(
                Guid.NewGuid(), DateTimeOffset.UtcNow, "D04.Email", "EmailDropped",
                null, path, null, new Dictionary<string, string>()), _ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { /* arrêt du service */ }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erreur lors de la publication de l'e-mail {Chemin}.", path);
        }
    }

    /// <summary>Trois essais : le fichier est stable quand on peut l'ouvrir en exclusivité (la copie est terminée).</summary>
    private async Task<bool> WaitUntilStableAsync(string path)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
                return true;
            }
            catch (IOException) { /* encore en cours d'écriture */ }
            catch (UnauthorizedAccessException) { /* idem */ }

            await Task.Delay(_retryDelay, _ct).ConfigureAwait(false);
        }
        return false;
    }
}