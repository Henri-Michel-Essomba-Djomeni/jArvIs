namespace JArvIs.Core.Storage;

public sealed record FeedbackEntry(Guid Id, Guid IncidentId, DateTimeOffset Timestamp, string Verdict, string? Note);