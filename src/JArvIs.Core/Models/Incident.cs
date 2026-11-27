namespace JArvIs.Core.Models;

public sealed record Incident(
    Guid Id,
    DateTimeOffset OpenedAt,
    IReadOnlyList<Guid> EventIds,
    IReadOnlyList<Guid> FindingIds,
    string? SubjectPath,
    int? SubjectProcessId);