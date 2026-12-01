using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;

namespace JArvIs.Detection.D05;

/// <summary>Répond à CheckUrl { url, origin } : publie un UrlObserved et renvoie { verdict, findings }. Sans droits administrateur.</summary>
public sealed class UrlIpcHandler : IIpcHandler
{
    private const int MaxUrlLength = 2048;

    private readonly UrlAnalyzer _analyzer;
    private readonly IEventPublisher _publisher;

    public UrlIpcHandler(UrlAnalyzer analyzer, IEventPublisher publisher)
    {
        _analyzer = analyzer;
        _publisher = publisher;
    }

    public IReadOnlyCollection<string> MessageTypes { get; } = new[] { "CheckUrl" };

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        if (payload.ValueKind != JsonValueKind.Object ||
            !payload.TryGetProperty("url", out var urlProperty) ||
            urlProperty.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(urlProperty.GetString()) ||
            urlProperty.GetString()!.Length > MaxUrlLength)
        {
            return new { verdict = "Non analysable", findings = Array.Empty<Finding>(), error = "Adresse manquante ou trop longue." };
        }

        var url = urlProperty.GetString()!.Trim();
        var origin = payload.TryGetProperty("origin", out var o) && o.ValueKind == JsonValueKind.String && o.GetString() == "clipboard"
            ? "clipboard"
            : "user";

        var analysis = _analyzer.Analyze(url);

        // On publie aussi l'adresse dans le pipeline, pour que les findings arrivent à la corrélation.
        if (analysis.Error is null)
        {
            await _publisher.PublishAsync(new SecurityEvent(
                Guid.NewGuid(), DateTimeOffset.UtcNow, "D05.Web", "UrlObserved",
                null, null, null,
                new Dictionary<string, string> { ["Url"] = url, ["Origin"] = origin }), ct).ConfigureAwait(false);
        }

        return new { verdict = analysis.Verdict, findings = analysis.Findings, error = analysis.Error };
    }
}