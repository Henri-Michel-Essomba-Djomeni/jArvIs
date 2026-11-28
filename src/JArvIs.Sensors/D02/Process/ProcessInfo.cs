namespace JArvIs.Sensors.D02.Process;

public sealed record ProcessInfo(
    int ProcessId,
    int ParentProcessId,
    string? ImagePath,
    string? CommandLine,
    DateTimeOffset StartTimeUtc);
