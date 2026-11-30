using System.Text.Json;

namespace JArvIs.UI.ViewModels;

/// <summary>Notification ConfirmationRequired (annexe F).</summary>
public sealed record ConfirmationRequestDto(
    Guid IncidentId, int RiskScore, string Reasoning, List<JsonElement> ProposedActions);