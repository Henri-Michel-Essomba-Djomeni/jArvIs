namespace JArvIs.Core.Models;

public sealed record JournalEntry(
    Guid Id, DateTimeOffset Timestamp, string Level, string Category,
    string Message, Guid? IncidentId, string? DataJson);