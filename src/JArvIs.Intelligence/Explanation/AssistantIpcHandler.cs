using System.Text.Json;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using Microsoft.Extensions.Logging;

namespace JArvIs.Intelligence.Explanation;

/// <summary>
/// Message AskAssistant (non administrateur) : { question, incidentId? } -> { answer, onlineAvailable, source }.
/// Sans incidentId, on prend l'incident le plus récent (24.5).
/// </summary>
public sealed class AssistantIpcHandler : IIpcHandler
{
    public const string AskAssistant = "AskAssistant";
    private const int MaxQuestionLength = 500;
    private const string BadRequestAnswer = "Je n'ai pas compris la question.";

    private static readonly string[] Types = [AskAssistant];

    private readonly Explainer _explainer;
    private readonly IIncidentRepository _incidents;
    private readonly ILogger<AssistantIpcHandler> _logger;

    public AssistantIpcHandler(Explainer explainer, IIncidentRepository incidents, ILogger<AssistantIpcHandler> logger)
    {
        _explainer = explainer;
        _incidents = incidents;
        _logger = logger;
    }

    public IReadOnlyCollection<string> MessageTypes => Types;

    public bool RequiresAdmin(string messageType) => false;

    public async Task<object?> HandleAsync(string messageType, JsonElement payload, CancellationToken ct)
    {
        if (messageType != AskAssistant)
            return new AskAssistantResult(BadRequestAnswer, _explainer.OnlineAvailable, LlmSources.Offline);

        if (!TryParse(payload, out var question, out var incidentId))
            return new AskAssistantResult(BadRequestAnswer, _explainer.OnlineAvailable, LlmSources.Offline);

        var report = await LoadReportAsync(incidentId, ct).ConfigureAwait(false);
        var answer = await _explainer.AnswerDetailedAsync(question, report, ct).ConfigureAwait(false);
        return new AskAssistantResult(answer.Text, _explainer.OnlineAvailable, answer.Source);
    }

    private async Task<IncidentReport?> LoadReportAsync(Guid? incidentId, CancellationToken ct)
    {
        try
        {
            var id = incidentId;
            if (id is null)
            {
                var recent = await _incidents.ListAsync(null, 1, ct).ConfigureAwait(false);
                if (recent.Count > 0) id = recent[0].Incident.Id;
            }

            return id is null ? null : await _incidents.GetReportAsync(id.Value, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "D11 : impossible de charger l'incident pour AskAssistant.");
            return null;
        }
    }

    private static bool TryParse(JsonElement payload, out string question, out Guid? incidentId)
    {
        question = string.Empty;
        incidentId = null;

        if (payload.ValueKind != JsonValueKind.Object) return false;

        if (!payload.TryGetProperty("question", out var q) || q.ValueKind != JsonValueKind.String) return false;
        var text = q.GetString()?.Trim();
        if (string.IsNullOrEmpty(text)) return false;
        question = text.Length > MaxQuestionLength ? text[..MaxQuestionLength] : text;

        if (payload.TryGetProperty("incidentId", out var id) && id.ValueKind != JsonValueKind.Null)
        {
            if (id.ValueKind != JsonValueKind.String || !Guid.TryParse(id.GetString(), out var parsed)) return false;
            incidentId = parsed;
        }

        return true;
    }
}
