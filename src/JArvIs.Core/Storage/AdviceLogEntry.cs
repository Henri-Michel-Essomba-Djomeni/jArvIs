namespace JArvIs.Core.Storage;

public sealed record AdviceLogEntry(Guid Id, string AdviceId, DateTimeOffset ShownAt, string Status, DateTimeOffset? RespondedAt);