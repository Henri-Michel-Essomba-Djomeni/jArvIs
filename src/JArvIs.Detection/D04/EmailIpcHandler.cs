using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Detection.D04;

/// <summary>Répond à AnalyzeEmail { path } avec { verdict, findings[] }. Accessible sans droits administrateur.</summary>
public sealed class EmailIpcHandler : IIpcHandler
{
    private readonly EmlAnalyzer _analyzer;

    public EmailIpcHandler(EmlAnalyzer analyzer) => _analyzer = analyzer;

    public IReadOnlyCollection<string> MessageTypes { get; } = new[] { "AnalyzeEmail" };

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        if (payload.ValueKind != JsonValueKind.Object ||
            !payload.TryGetProperty("path", out var pathProperty) ||
            pathProperty.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(pathProperty.GetString()))
        {
            return new { verdict = "Non analysable", findings = Array.Empty<Finding>(), error = "Chemin manquant." };
        }

        var path = pathProperty.GetString()!;
        var result = await Task.Run(() => _analyzer.AnalyzeFile(path), ct).ConfigureAwait(false);
        return new { verdict = result.Verdict, findings = result.Findings, error = result.Error };
    }
}