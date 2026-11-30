namespace JArvIs.Decision.Planning;

/// <summary>Ce sur quoi une action pourrait porter, résolu par le DecisionEngine.</summary>
public sealed record IncidentTargets(
    int? ProcessId, string? FilePath, IReadOnlyList<string> PublicAddresses, bool HasProtectedTarget);