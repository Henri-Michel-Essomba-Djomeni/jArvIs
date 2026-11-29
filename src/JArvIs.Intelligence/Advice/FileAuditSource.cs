using System.Text.Json;
using System.Text.Json.Serialization;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Advice;

/// <summary>
/// Lit le rapport Logs\audit-*.json le plus récent sans jamais lire ni exposer le champ Detail.
/// </summary>
public sealed class FileAuditSource : IAuditSource
{
    private const string AuditCategory = "audit";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private enum LocalAuditStatus
    {
        Pass,
        Warn,
        Fail,
        Unknown
    }

    // Ne déclare volontairement ni Detail ni aucun autre champ sensible.
    private sealed record LocalAuditItem(
        string? Id,
        string? Title,
        LocalAuditStatus Status,
        Severity Severity,
        string? Recommendation);

    private sealed record LocalAuditReport(IReadOnlyList<LocalAuditItem>? Items);

    private readonly JArvIsPaths _paths;
    private readonly ILogger<FileAuditSource> _logger;

    public FileAuditSource(JArvIsPaths paths, ILogger<FileAuditSource> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AdviceCandidate>> GetCandidatesAsync(CancellationToken ct)
    {
        try
        {
            if (!Directory.Exists(_paths.Logs))
                return [];

            var latest = new DirectoryInfo(_paths.Logs)
                .EnumerateFiles("audit-*.json")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ThenByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (latest is null)
                return [];

            var json = await File.ReadAllTextAsync(latest.FullName, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json))
                return [];

            var report = JsonSerializer.Deserialize<LocalAuditReport>(json, JsonOptions);
            if (report?.Items is null || report.Items.Count == 0)
                return [];

            return report.Items
                .Where(item =>
                    (item.Status == LocalAuditStatus.Fail || item.Status == LocalAuditStatus.Warn) &&
                    !string.IsNullOrWhiteSpace(item.Id) &&
                    !string.IsNullOrWhiteSpace(item.Recommendation))
                .OrderBy(item => item.Status == LocalAuditStatus.Fail ? 0 : 1)
                .ThenByDescending(item => (int)item.Severity)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .Select(item => new AdviceCandidate(
                    Id: item.Id!.Trim(),
                    Category: AuditCategory,
                    FallbackText: item.Recommendation!.Trim(),
                    Priority: (item.Status == LocalAuditStatus.Fail ? 100 : 0) + (int)item.Severity))
                .ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _logger.LogWarning(ex, "D11 : rapport d'audit illisible ou invalide dans {LogsDir}.", _paths.Logs);
            return [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "D11 : erreur inattendue lors de la lecture du rapport d'audit.");
            return [];
        }
    }
}
