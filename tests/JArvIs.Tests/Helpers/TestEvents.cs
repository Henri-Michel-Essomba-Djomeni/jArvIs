using JArvIs.Core.Models;

namespace JArvIs.Tests.Helpers;

internal static class TestEvents
{
    public static SecurityEvent New(string kind = "ProcessStarted") => new(
        Guid.NewGuid(),
        DateTimeOffset.UtcNow,
        "Test.Source",
        kind,
        ProcessId: null,
        Path: null,
        Sha256: null,
        Data: new Dictionary<string, string>());
}