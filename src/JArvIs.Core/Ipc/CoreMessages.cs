namespace JArvIs.Core.Ipc;

public sealed record GetIncidentsRequest(string? Status, int? Limit);

public sealed record IncidentSummary(
    Guid Id, DateTimeOffset OpenedAt, DateTimeOffset UpdatedAt, string Status, int RiskScore,
    string? SubjectPath, int? SubjectPid);

public sealed record IncidentIdRequest(Guid IncidentId);

public sealed record GetJournalRequest(DateTimeOffset? Since, string? Category, Guid? IncidentId, int? Limit);

public sealed record GetQuarantineRequest(bool? IncludeRestored);

public sealed record QuarantineItem(
    Guid Id, string OriginalPath, string Sha256, DateTimeOffset QuarantinedAt, DateTimeOffset? RestoredAt);

public sealed record ModuleInfo(string Code, bool Enabled);

public sealed record SetModuleRequest(string Code, bool Enabled);

public sealed record SetAutonomyRequest(int ObserveBelow, int AutoActFrom, bool AllowAutoActions);

public sealed record RestoreQuarantineRequest(Guid Id);

public sealed record OkResponse(bool Ok);