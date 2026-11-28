namespace JArvIs.Core.Models;

public sealed record SecurityEvent(
    Guid Id,
    DateTimeOffset Timestamp,
    string Source,   // ex. "D02.Process", "D03.Network"
    string Kind,     // ex. "ProcessStarted", "FileModified", "ConnectionOpened"
    int? ProcessId,
    string? Path,
    string? Sha256,
    IReadOnlyDictionary<string, string> Data);