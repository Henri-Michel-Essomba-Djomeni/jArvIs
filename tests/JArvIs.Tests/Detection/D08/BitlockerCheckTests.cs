using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Tests.Detection.D08;

public sealed class BitlockerCheckTests
{
    [Fact]
    public async Task RunAsync_ProtectionStatus1_ReturnsPass()
    {
        var wmi = new FakeWmiReader([new Dictionary<string, object?> { ["ProtectionStatus"] = 1u }]);
        var result = await new BitlockerCheck(wmi).RunAsync(CancellationToken.None);

        Assert.Equal("D08-BITLOCKER", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_ProtectionStatus0_ReturnsWarnLow()
    {
        var wmi = new FakeWmiReader([new Dictionary<string, object?> { ["ProtectionStatus"] = 0u }]);
        var result = await new BitlockerCheck(wmi).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Low, result.Severity);
    }

    [Fact]
    public async Task RunAsync_NamespaceAbsent_ReturnsUnknown()
    {
        var wmi = new FakeWmiReader(null);
        var result = await new BitlockerCheck(wmi).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    private sealed class FakeWmiReader(IReadOnlyList<IReadOnlyDictionary<string, object?>>? rows) : IWmiReader
    {
        public IReadOnlyList<IReadOnlyDictionary<string, object?>>? Query(string wmiNamespace, string wqlQuery) => rows;
    }
}
