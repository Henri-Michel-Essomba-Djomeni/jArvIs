using System.Globalization;
using System.Text.Json;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Advice;

/// <summary>Charge config/advice.json via JArvIsPaths.Config et le recharge automatiquement s'il change.</summary>
public sealed class AdviceConfigProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly string[] TimeFormats = ["HH:mm", "H:mm"];

    private sealed record CategoriesDto(bool? Audit, bool? Habits);
    private sealed record AdviceConfigDto(bool? Enabled, int? FrequencyHours, CategoriesDto? Categories, string[]? QuietHours);

    private readonly string _filePath;
    private readonly ILogger<AdviceConfigProvider> _logger;
    private readonly object _lock = new();
    private AdviceConfig _current = new();
    private DateTime _loadedWriteTimeUtc;
    private long _loadedLength = -1;

    public AdviceConfigProvider(JArvIsPaths paths, ILogger<AdviceConfigProvider> logger)
    {
        _filePath = Path.Combine(paths.Config, "advice.json");
        _logger = logger;
    }

    /// <summary>Retourne la configuration courante (rechargée si le fichier a changé).</summary>
    public AdviceConfig Get()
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
                        _current = new AdviceConfig();
                        _loadedWriteTimeUtc = default;
                        _loadedLength = -1;
                    }
                    return _current;
                }

                if (info.LastWriteTimeUtc != _loadedWriteTimeUtc || info.Length != _loadedLength)
                {
                    _current = LoadFromDisk();
                    info.Refresh();
                    _loadedWriteTimeUtc = info.LastWriteTimeUtc;
                    _loadedLength = info.Length;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "D11 : impossible de vérifier {Fichier}, configuration conservée.", _filePath);
            }

            return _current;
        }
    }

    private AdviceConfig LoadFromDisk()
    {
        var defaults = new AdviceConfig();
        try
        {
            var raw = File.ReadAllText(_filePath);
            if (string.IsNullOrWhiteSpace(raw))
            {
                _logger.LogWarning("D11 : {Fichier} vide, valeurs par défaut utilisées.", _filePath);
                return defaults;
            }

            var dto = JsonSerializer.Deserialize<AdviceConfigDto>(raw, JsonOptions);
            if (dto is null)
            {
                _logger.LogWarning("D11 : {Fichier} null, valeurs par défaut utilisées.", _filePath);
                return defaults;
            }

            var frequencyHours = dto.FrequencyHours ?? defaults.FrequencyHours;
            if (frequencyHours <= 0 || frequencyHours > 24 * 365)
            {
                _logger.LogWarning("D11 : frequencyHours invalide ({Valeur}) dans {Fichier}, valeurs par défaut utilisées.",
                    frequencyHours, _filePath);
                return defaults;
            }

            if (!TryParseQuietHours(dto.QuietHours, defaults, out var quietStart, out var quietEnd))
            {
                _logger.LogWarning("D11 : quietHours invalide dans {Fichier}, valeurs par défaut utilisées.", _filePath);
                return defaults;
            }

            var categories = new AdviceCategories(
                Audit: dto.Categories?.Audit ?? defaults.Categories.Audit,
                Habits: dto.Categories?.Habits ?? defaults.Categories.Habits);

            return new AdviceConfig(
                Enabled: dto.Enabled ?? defaults.Enabled,
                FrequencyHours: frequencyHours,
                Categories: categories,
                QuietStart: quietStart,
                QuietEnd: quietEnd);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "D11 : lecture invalide de {Fichier}, valeurs par défaut utilisées.", _filePath);
            return defaults;
        }
    }

    private static bool TryParseQuietHours(
        string[]? quietHours,
        AdviceConfig defaults,
        out TimeOnly? start,
        out TimeOnly? end)
    {
        if (quietHours is null)
        {
            start = defaults.QuietStart;
            end = defaults.QuietEnd;
            return true;
        }

        if (quietHours.Length == 0)
        {
            start = null;
            end = null;
            return true;
        }

        if (quietHours.Length != 2 ||
            string.IsNullOrWhiteSpace(quietHours[0]) ||
            string.IsNullOrWhiteSpace(quietHours[1]) ||
            !TimeOnly.TryParseExact(quietHours[0].Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedStart) ||
            !TimeOnly.TryParseExact(quietHours[1].Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedEnd))
        {
            start = null;
            end = null;
            return false;
        }

        start = parsedStart;
        end = parsedEnd;
        return true;
    }
}
