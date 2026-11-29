using JArvIs.Core.Models;

namespace JArvIs.Core.Storage;

public sealed record IncidentRecord(
    Incident Incident, int RiskScore, string Status, string? DecisionJson,
    DateTimeOffset UpdatedAt, DateTimeOffset? ClosedAt);