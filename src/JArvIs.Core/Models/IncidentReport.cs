namespace JArvIs.Core.Models;

public sealed record IncidentReport(
    Incident Incident,
    IReadOnlyList<SecurityEvent> Events,
    IReadOnlyList<Finding> Findings,
    Decision Decision,
    IReadOnlyList<ActionResult> Actions);