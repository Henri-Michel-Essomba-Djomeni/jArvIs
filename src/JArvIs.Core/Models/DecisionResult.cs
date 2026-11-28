namespace JArvIs.Core.Models;

public sealed record DecisionResult(
    Incident Incident, IReadOnlyList<Finding> Findings, Decision Decision);