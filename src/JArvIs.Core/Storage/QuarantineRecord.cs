namespace JArvIs.Core.Storage;

public sealed record QuarantineRecord(
    Guid Id, Guid? IncidentId, string OriginalPath, string Sha256, string StoredPath,
    DateTimeOffset QuarantinedAt, DateTimeOffset? RestoredAt);