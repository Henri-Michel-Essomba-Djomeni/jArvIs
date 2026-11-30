namespace JArvIs.Core.Storage;

public sealed record PurgeResult(int JournalRows, int EventRows, int IncidentRows);