namespace JArvIs.Core.Storage;

public sealed record PendingConfirmation(Guid IncidentId, DateTimeOffset CreatedAt, string Status);