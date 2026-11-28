using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JArvIs.Core.Models;
using Microsoft.Extensions.Logging;

namespace JArvIs.Detection.D01.Rules;

/// <summary>Modèle JSON d'une règle de détection D01 (<c>*.jvrule.json</c>).</summary>
public sealed class RuleFile
{
    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public string Id { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Severity Severity { get; set; } = (Severity)(-1);
    public string Match { get; set; } = "all";
    public List<RulePattern> Patterns { get; set; } = new();

    /// <summary>
    /// Désérialise une règle JSON de manière tolérante : en cas de JSON invalide,
    /// journalise un avertissement et retourne <c>false</c>.
    /// </summary>
    public static bool TryDeserialize(string json, ILogger logger, string sourceName, out RuleFile? rule)
    {
        try
        {
            rule = JsonSerializer.Deserialize<RuleFile>(json, JsonOptions);
            if (rule is null)
            {
                logger.LogWarning("Règle {Source} ignorée : contenu JSON nul.", sourceName);
                return false;
            }
            return true;
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Règle {Source} ignorée : JSON invalide ou sévérité inconnue.", sourceName);
            rule = null;
            return false;
        }
    }

    internal bool TryCompile(ILogger logger, string sourceName, out CompiledRule? compiled)
    {
        compiled = null;

        if (string.IsNullOrWhiteSpace(Id))
        {
            logger.LogWarning("Règle {Source} ignorée : identifiant vide.", sourceName);
            return false;
        }

        if (!Enum.IsDefined(Severity))
        {
            logger.LogWarning("Règle {Id} ({Source}) ignorée : sévérité inconnue ou absente.", Id, sourceName);
            return false;
        }

        bool matchAll;
        if (string.Equals(Match, "all", StringComparison.OrdinalIgnoreCase))
        {
            matchAll = true;
        }
        else if (string.Equals(Match, "any", StringComparison.OrdinalIgnoreCase))
        {
            matchAll = false;
        }
        else
        {
            logger.LogWarning("Règle {Id} ({Source}) ignorée : mode de correspondance invalide '{Match}'.",
                Id, sourceName, Match);
            return false;
        }

        if (Patterns is null || Patterns.Count == 0)
        {
            logger.LogWarning("Règle {Id} ({Source}) ignorée : aucun motif défini.", Id, sourceName);
            return false;
        }

        var compiledPatterns = new byte[Patterns.Count][];
        for (var i = 0; i < Patterns.Count; i++)
        {
            if (!TryCompilePattern(Patterns[i], out var bytes, out var reason))
            {
                logger.LogWarning("Règle {Id} ({Source}) ignorée : motif #{Index} invalide ({Raison}).",
                    Id, sourceName, i, reason);
                return false;
            }
            compiledPatterns[i] = bytes;
        }

        var trimmedId = Id.Trim();
        var description = Description?.Trim() ?? string.Empty;
        compiled = new CompiledRule(
            new RuleMatch(trimmedId, description, Severity),
            matchAll,
            compiledPatterns);
        return true;
    }

    private static bool TryCompilePattern(RulePattern? pattern, out byte[] bytes, out string reason)
    {
        bytes = [];
        if (pattern is null)
        {
            reason = "motif nul";
            return false;
        }

        if (string.IsNullOrWhiteSpace(pattern.Type))
        {
            reason = "type absent";
            return false;
        }

        var type = pattern.Type.Trim();
        if (string.Equals(type, "ascii", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(pattern.Value))
            {
                reason = "valeur ASCII vide";
                return false;
            }
            bytes = Encoding.ASCII.GetBytes(pattern.Value);
            reason = string.Empty;
            return true;
        }

        if (string.Equals(type, "utf16", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(pattern.Value))
            {
                reason = "valeur UTF-16 vide";
                return false;
            }
            bytes = Encoding.Unicode.GetBytes(pattern.Value);
            reason = string.Empty;
            return true;
        }

        if (string.Equals(type, "hex", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(pattern.Value))
            {
                reason = "valeur hexadécimale vide";
                return false;
            }

            var tokens = pattern.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0)
            {
                reason = "valeur hexadécimale vide";
                return false;
            }

            var parsed = new byte[tokens.Length];
            for (var i = 0; i < tokens.Length; i++)
            {
                if (tokens[i].Length != 2 ||
                    !byte.TryParse(tokens[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out parsed[i]))
                {
                    reason = $"octet hexadécimal mal formé '{tokens[i]}'";
                    return false;
                }
            }

            bytes = parsed;
            reason = string.Empty;
            return true;
        }

        reason = $"type inconnu '{pattern.Type}'";
        return false;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
