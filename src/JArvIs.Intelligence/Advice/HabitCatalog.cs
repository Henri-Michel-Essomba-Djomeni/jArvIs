using System.Text.Json;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Advice;

/// <summary>Charge rules/advice.fr.json dans l'ordre du fichier (conseils d'habitudes uniquement).</summary>
public sealed class HabitCatalog
{
    private const string HabitsCategory = "habits";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private sealed record HabitEntryDto(string? Id, string? Category, string? Text);

    private readonly string _filePath;
    private readonly ILogger<HabitCatalog> _logger;
    private readonly object _lock = new();
    private IReadOnlyList<AdviceCandidate> _cached = [];
    private HashSet<string> _knownIds = new(StringComparer.Ordinal);
    private DateTime _loadedWriteTimeUtc;
    private long _loadedLength = -1;

    public HabitCatalog(JArvIsPaths paths, ILogger<HabitCatalog> logger)
    {
        _filePath = Path.Combine(paths.Rules, "advice.fr.json");
        _logger = logger;
    }

    /// <summary>Retourne la liste ordonnée des conseils d'habitude.</summary>
    public IReadOnlyList<AdviceCandidate> GetAll()
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _cached;
        }
    }

    /// <summary>Indique si cet identifiant existe dans le catalogue d'habitudes.</summary>
    public bool Contains(string adviceId)
    {
        EnsureLoaded();
        lock (_lock)
        {
            return _knownIds.Contains(adviceId);
        }
    }

    private void EnsureLoaded()
    {
        lock (_lock)
        {
            try
            {
                var info = new FileInfo(_filePath);
                if (!info.Exists)
                {
                    if (_loadedLength != -1)
                    {
                        _cached = [];
                        _knownIds = new HashSet<string>(StringComparer.Ordinal);
                        _loadedWriteTimeUtc = default;
                        _loadedLength = -1;
                    }
                    return;
                }

                if (info.LastWriteTimeUtc == _loadedWriteTimeUtc && info.Length == _loadedLength)
                    return;

                var raw = File.ReadAllText(_filePath);
                var entries = JsonSerializer.Deserialize<List<HabitEntryDto>>(raw, JsonOptions);
                var result = new List<AdviceCandidate>();
                var ids = new HashSet<string>(StringComparer.Ordinal);

                if (entries is not null)
                {
                    foreach (var entry in entries)
                    {
                        if (string.IsNullOrWhiteSpace(entry.Id) ||
                            string.IsNullOrWhiteSpace(entry.Text) ||
                            !string.Equals(entry.Category?.Trim(), HabitsCategory, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        var trimmedId = entry.Id.Trim();
                        if (!ids.Add(trimmedId))
                        {
                            _logger.LogWarning("D11 : identifiant en double ignoré dans advice.fr.json : {Id}.", trimmedId);
                            continue;
                        }

                        result.Add(new AdviceCandidate(trimmedId, HabitsCategory, entry.Text.Trim(), Priority: 0));
                    }
                }

                info.Refresh();
                _cached = result;
                _knownIds = ids;
                _loadedWriteTimeUtc = info.LastWriteTimeUtc;
                _loadedLength = info.Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _logger.LogWarning(ex, "D11 : impossible de charger {Fichier}.", _filePath);
                _cached = [];
                _knownIds = new HashSet<string>(StringComparer.Ordinal);
            }
        }
    }
}
