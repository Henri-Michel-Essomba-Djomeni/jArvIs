using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Trust;

/// <summary>
/// Magasin de hash dangereux chargé depuis <c>rules/known_bad_hashes.txt</c>.
/// Le fichier est rechargé automatiquement s'il est modifié.
/// </summary>
public sealed class KnownBadHashStore : IDisposable
{
    private readonly string _filePath;
    private readonly ILogger<KnownBadHashStore> _logger;
    private readonly Lock _reloadLock = new();
    private readonly FileSystemWatcher? _watcher;

    private volatile Dictionary<string, string> _hashes;
    private volatile bool _dirty;
    private bool _loadedExists;
    private DateTime _loadedWriteTimeUtc;
    private long _loadedLength;
    private bool _disposed;

    public KnownBadHashStore(JArvIsPaths paths, ILogger<KnownBadHashStore> logger)
    {
        _logger = logger;
        _filePath = Path.Combine(paths.Rules, "known_bad_hashes.txt");
        _hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        ReloadCore(logCount: false);

        var directory = Path.GetDirectoryName(_filePath);
        if (directory is not null && Directory.Exists(directory))
        {
            _watcher = new FileSystemWatcher(directory, Path.GetFileName(_filePath))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
            _watcher.Renamed += OnFileRenamed;
        }
    }

    /// <summary>Indique si le hash SHA-256 est connu comme dangereux.</summary>
    public bool Contains(string sha256) => TryGetName(sha256, out _);

    /// <summary>Tente d'obtenir le nom associé au hash dangereux.</summary>
    public bool TryGetName(string sha256, out string name)
    {
        if (string.IsNullOrWhiteSpace(sha256))
        {
            name = string.Empty;
            return false;
        }

        EnsureFresh();
        if (_hashes.TryGetValue(sha256.Trim(), out var found))
        {
            name = found;
            return true;
        }

        name = string.Empty;
        return false;
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        _dirty = true;
        TryReloadFromWatcher();
    }

    private void OnFileRenamed(object sender, RenamedEventArgs e)
    {
        _dirty = true;
        TryReloadFromWatcher();
    }

    private void TryReloadFromWatcher()
    {
        if (_disposed)
            return;

        // Un éditeur peut verrouiller brièvement le fichier lors d'une écriture : quelques courts essais.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (_disposed)
                return;

            try
            {
                lock (_reloadLock)
                {
                    if (_disposed)
                        return;

                    ReloadCore(logCount: true);
                }
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 2)
                {
                    _logger.LogWarning(ex, "Impossible de recharger {Chemin} pour le moment.", _filePath);
                    return;
                }
                Thread.Sleep(50);
            }
        }
    }

    private void EnsureFresh()
    {
        var info = new FileInfo(_filePath);
        var exists = info.Exists;
        var writeTimeUtc = exists ? info.LastWriteTimeUtc : DateTime.MinValue;
        var length = exists ? info.Length : -1L;

        if (!_dirty &&
            exists == _loadedExists &&
            writeTimeUtc == _loadedWriteTimeUtc &&
            length == _loadedLength)
        {
            return;
        }

        lock (_reloadLock)
        {
            if (_disposed)
                return;

            info.Refresh();
            exists = info.Exists;
            writeTimeUtc = exists ? info.LastWriteTimeUtc : DateTime.MinValue;
            length = exists ? info.Length : -1L;

            if (!_dirty &&
                exists == _loadedExists &&
                writeTimeUtc == _loadedWriteTimeUtc &&
                length == _loadedLength)
            {
                return;
            }

            try
            {
                ReloadCore(logCount: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Impossible de recharger {Chemin}.", _filePath);
            }
        }
    }

    private void ReloadCore(bool logCount)
    {
        var info = new FileInfo(_filePath);
        var exists = info.Exists;
        var writeTimeUtc = exists ? info.LastWriteTimeUtc : DateTime.MinValue;
        var length = exists ? info.Length : -1L;

        Dictionary<string, string> loaded;
        try
        {
            loaded = HashListLoader.Load(_filePath, _logger, "de hash dangereux");
        }
        catch (Exception ex) when (!logCount && (ex is IOException or UnauthorizedAccessException))
        {
            _logger.LogWarning(ex, "Impossible de charger {Chemin}.", _filePath);
            loaded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        _hashes = loaded;
        _loadedExists = exists;
        _loadedWriteTimeUtc = writeTimeUtc;
        _loadedLength = length;
        _dirty = false;

        if (logCount)
            _logger.LogInformation("Hash dangereux rechargés depuis {Chemin} ({Count}).", _filePath, loaded.Count);
    }

    public void Dispose()
    {
        _disposed = true;
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Changed -= OnFileChanged;
            _watcher.Created -= OnFileChanged;
            _watcher.Deleted -= OnFileChanged;
            _watcher.Renamed -= OnFileRenamed;
            _watcher.Dispose();
        }
    }
}
