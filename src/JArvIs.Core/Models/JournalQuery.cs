namespace JArvIs.Core.Models;

public sealed record JournalQuery(
    DateTimeOffset? Since = null, string? Category = null, Guid? IncidentId = null, int Limit = 200);