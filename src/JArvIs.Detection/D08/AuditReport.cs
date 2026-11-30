namespace JArvIs.Detection.D08;

/// <summary>Rapport complet d'un audit système.</summary>
public sealed record AuditReport(
    DateTimeOffset GeneratedAt,
    IReadOnlyList<AuditItem> Items);
