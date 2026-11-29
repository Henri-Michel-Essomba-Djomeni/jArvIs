using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Tests.Detection.D08;

public sealed class DefenderCheckTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunAsync_ActiveAndSignatures3DaysOld_ReturnsPass()
    {
        var wmi = new FakeWmiReader([
            new Dictionary<string, object?>
            {
                ["RealTimeProtectionEnabled"] = true,
                ["AntivirusSignatureLastUpdated"] = FixedNow.AddDays(-3).UtcDateTime
            }
        ]);

        var result = await new DefenderCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal("D08-DEFENDER", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_ProtectionInactive_ReturnsFailHigh()
    {
        var wmi = new FakeWmiReader([
            new Dictionary<string, object?>
            {
                ["RealTimeProtectionEnabled"] = false,
                ["AntivirusSignatureLastUpdated"] = FixedNow.AddDays(-1).UtcDateTime
            }
        ]);

        var result = await new DefenderCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Fail, result.Status);
        Assert.Equal(Severity.High, result.Severity);
    }

    [Fact]
    public async Task RunAsync_Signatures10DaysOld_ReturnsWarnMedium()
    {
        var wmi = new FakeWmiReader([
            new Dictionary<string, object?>
            {
                ["RealTimeProtectionEnabled"] = true,
                ["AntivirusSignatureLastUpdated"] = FixedNow.AddDays(-10).UtcDateTime
            }
        ]);

        var result = await new DefenderCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
    }

    [Fact]
    public async Task RunAsync_WmiClassAbsent_ReturnsUnknown()
    {
        var wmi = new FakeWmiReader(null);

        var result = await new DefenderCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    private sealed class FakeWmiReader(IReadOnlyList<IReadOnlyDictionary<string, object?>>? rows) : IWmiReader
    {
        public IReadOnlyList<IReadOnlyDictionary<string, object?>>? Query(string wmiNamespace, string wqlQuery) => rows;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
