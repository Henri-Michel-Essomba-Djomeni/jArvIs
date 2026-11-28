using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Sensors.D02.Files;

/// <summary>Un FileSystemWatcher par dossier surveillé (chapitre 16.5). Ne dit pas quel processus écrit.</summary>
public sealed class FileSensor : ISensor
{
    private readonly ILogger<FileSensor> _logger;
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly FileChangeCoalescer _coalescer = new();
    private readonly string _jarvisRoot = WatchedFolders.DefaultJarvisRoot();
    private IEventPublisher? _publisher;
    private CancellationToken _ct;

    public FileSensor(ILogger<FileSensor> logger) => _logger = logger;

    public string Name => "D02.FileSensor";
    public string ModuleCode => "D02";

    public Task StartAsync(IEventPublisher publisher, CancellationToken ct)
    {
        _publisher = publisher;
        _ct = ct;

        foreach (var folder in WatchedFolders.Enumerate(WatchedFolders.DefaultUsersRoot(), WatchedFolders.DefaultLabRoot()))
        {
            try
            {
                var watcher = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = true,
                    InternalBufferSize = 65536,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
                                 | NotifyFilters.LastWrite | NotifyFilters.Size,
                };
                watcher.Created += OnCreated;
                watcher.Changed += OnChanged;
                watcher.Renamed += OnRenamed;
                watcher.Deleted += OnDeleted;
                watcher.Error += OnError;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "D02 : impossible de surveiller {Folder}.", folder);
            }
        }
        _logger.LogInformation("D02 : {Count} dossier(s) surveillé(s).", _watchers.Count);
        return Task.CompletedTask;
    }

    private void OnCreated(object sender, FileSystemEventArgs e)
    {
        if (WatchedFolders.IsIgnored(e.FullPath, _jarvisRoot) || Directory.Exists(e.FullPath)) return;
        Publish("FileCreated", e.FullPath);
        _ = Task.Run(() => CheckDownloadAsync(e.FullPath));
    }

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        if (e.ChangeType != WatcherChangeTypes.Changed) return;
        if (WatchedFolders.IsIgnored(e.FullPath, _jarvisRoot) || Directory.Exists(e.FullPath)) return;
        if (!_coalescer.ShouldPublish(e.FullPath)) return;
        Publish("FileModified", e.FullPath);
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        if (WatchedFolders.IsIgnored(e.FullPath, _jarvisRoot) && WatchedFolders.IsIgnored(e.OldFullPath, _jarvisRoot)) return;
        Publish("FileRenamed", e.FullPath, new Dictionary<string, string> { ["OldPath"] = e.OldFullPath });
    }

    private void OnDeleted(object sender, FileSystemEventArgs e)
    {
        if (WatchedFolders.IsIgnored(e.FullPath, _jarvisRoot)) return;
        Publish("FileDeleted", e.FullPath);
    }

    private void OnError(object sender, ErrorEventArgs e) =>
        _logger.LogWarning(e.GetException(), "D02 : erreur du FileSystemWatcher (tampon débordé ?).");

    /// <summary>Un fichier téléchargé porte ZoneId=3 ; le navigateur l'écrit un peu après la création.</summary>
    private async Task CheckDownloadAsync(string path)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), _ct);
            var motw = MotwReader.Read(path);
            if (motw is not { ZoneId: 3 }) return;

            var extra = new Dictionary<string, string> { ["ZoneId"] = "3" };
            if (motw.HostUrl is not null) extra["HostUrl"] = motw.HostUrl;
            if (motw.ReferrerUrl is not null) extra["ReferrerUrl"] = motw.ReferrerUrl;
            Publish("FileDownloaded", path, extra);
        }
        catch (OperationCanceledException) { /* arrêt du service */ }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D02 : lecture du Zone.Identifier impossible pour {Path}.", path);
        }
    }

    private void Publish(string kind, string path, Dictionary<string, string>? extra = null)
    {
        try
        {
            var data = new Dictionary<string, string>
            {
                ["Path"] = path,
                ["Extension"] = Path.GetExtension(path).ToLowerInvariant(),
            };
            if (extra is not null)
                foreach (var kv in extra) data[kv.Key] = kv.Value;

            var ev = new SecurityEvent(Guid.NewGuid(), DateTimeOffset.UtcNow, "D02.File", kind, null, path, null, data);
            _ = _publisher!.PublishAsync(ev).AsTask();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D02 : erreur à la publication de {Kind}.", kind);
        }
    }

    public Task StopAsync(CancellationToken ct)
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        return Task.CompletedTask;
    }
}
