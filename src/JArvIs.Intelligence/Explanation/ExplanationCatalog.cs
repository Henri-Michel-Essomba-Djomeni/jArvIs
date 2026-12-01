using System.Text.Json;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Charge rules/explanations.fr.json : une phrase par RuleId, ou par préfixe suivi de * (par exemple D01-YARA-*).
/// L'identifiant exact gagne ; sinon le préfixe le plus long.
/// </summary>
public sealed class ExplanationCatalog
{
    private readonly string _filePath;
    private readonly ILogger<ExplanationCatalog> _logger;
    private readonly object _lock = new();
    private Dictionary<string, string> _exact = new(StringComparer.Ordinal);
    private List<KeyValuePair<string, string>> _prefixes = new();
    private DateTime _loadedWriteTimeUtc;
    private long _loadedLength = -1;

    public ExplanationCatalog(JArvIsPaths paths, ILogger<ExplanationCatalog> logger)
    {
        _filePath = Path.Combine(paths.Rules, "explanations.fr.json");
        _logger = logger;
    }

    public string? Find(string ruleId)
    {
        lock (_lock)
        {
            Refresh();
            if (_exact.TryGetValue(ruleId, out var sentence)) return sentence;

            foreach (var (prefix, text) in _prefixes)
                if (ruleId.StartsWith(prefix, StringComparison.Ordinal)) return text;

            return null;
        }
    }

    private void Refresh()
    {
        try
        {
            var info = new FileInfo(_filePath);
            if (!info.Exists)
            {
                _exact = new Dictionary<string, string>(StringComparer.Ordinal);
                _prefixes = new List<KeyValuePair<string, string>>();
                _loadedLength = -1;
                return;
            }

            if (info.LastWriteTimeUtc == _loadedWriteTimeUtc && info.Length == _loadedLength) return;

            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_filePath))
                      ?? new Dictionary<string, string>();

            _exact = raw.Where(p => !p.Key.EndsWith('*'))
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
            _prefixes = raw.Where(p => p.Key.EndsWith('*'))
                .Select(p => new KeyValuePair<string, string>(p.Key[..^1], p.Value))
                .OrderByDescending(p => p.Key.Length)
                .ToList();

            _loadedWriteTimeUtc = info.LastWriteTimeUtc;
            _loadedLength = info.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "D11 : {Fichier} illisible, phrases précédentes conservées.", _filePath);
        }
    }
}
