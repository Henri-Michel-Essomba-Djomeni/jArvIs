using System.Text.Json;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>Charge config/llm.json via JArvIsPaths.Config et le recharge s'il change.</summary>
public sealed class LlmConfigProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _filePath;
    private readonly ILogger<LlmConfigProvider> _logger;
    private readonly object _lock = new();
    private LlmConfig _current = new();
    private DateTime _loadedWriteTimeUtc;
    private long _loadedLength = -1;

    public LlmConfigProvider(JArvIsPaths paths, ILogger<LlmConfigProvider> logger)
    {
        _filePath = Path.Combine(paths.Config, "llm.json");
        _logger = logger;
    }

    public LlmConfig Get()
    {
        lock (_lock)
        {
            try
            {
                var info = new FileInfo(_filePath);
                if (!info.Exists)
                {
                    _current = new LlmConfig();
                    _loadedWriteTimeUtc = default;
                    _loadedLength = -1;
                    return _current;
                }

                if (info.LastWriteTimeUtc != _loadedWriteTimeUtc || info.Length != _loadedLength)
                {
                    _current = LoadFromDisk();
                    _loadedWriteTimeUtc = info.LastWriteTimeUtc;
                    _loadedLength = info.Length;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "D11 : impossible de lire {Fichier}, configuration conservée.", _filePath);
            }

            return _current;
        }
    }

    private LlmConfig LoadFromDisk()
    {
        try
        {
            var raw = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(raw)) return new LlmConfig();

            var parsed = JsonSerializer.Deserialize<LlmConfig>(raw, JsonOptions) ?? new LlmConfig();
            var online = parsed.OnlineOrDefault;
            return parsed with
            {
                TimeoutSeconds = Math.Clamp(parsed.TimeoutSeconds, 1, 300),
                WarmupTimeoutSeconds = Math.Clamp(parsed.WarmupTimeoutSeconds, 1, 600),
                MaxTokens = Math.Clamp(parsed.MaxTokens, 50, 2000),
                Online = online with { TimeoutSeconds = Math.Clamp(online.TimeoutSeconds, 1, 120) }
            };
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "D11 : {Fichier} illisible, valeurs par défaut utilisées.", _filePath);
            return new LlmConfig();
        }
    }
}
