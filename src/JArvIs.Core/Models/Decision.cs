namespace JArvIs.Core.Models;

public sealed record Decision(
    Guid IncidentId,
    int RiskScore,   // 0 à 100
    IReadOnlyList<ActionKind> Actions,
    bool RequiresUserConfirmation,
    string Reasoning);