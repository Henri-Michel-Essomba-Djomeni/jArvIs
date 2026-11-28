using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Tests.Detection.D08;

public sealed class GuestCheckTests
{
    [Fact]
    public async Task RunAsync_GuestDisabled_ReturnsPass()
    {
        var wmi = new FakeWmiReader([new Dictionary<string, object?> { ["Disabled"] = true }]);
        var result = await new GuestCheck(wmi).RunAsync(CancellationToken.None);

        Assert.Equal("D08-GUEST", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_GuestEnabled_ReturnsWarnMedium()
    {
        var wmi = new FakeWmiReader([new Dictionary<string, object?> { ["Disabled"] = false }]);
        var result = await new GuestCheck(wmi).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
    }

    [Fact]
    public async Task RunAsync_GuestAbsent_ReturnsUnknown()
    {
        var wmi = new FakeWmiReader([]);
        var result = await new GuestCheck(wmi).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    private sealed class FakeWmiReader(IReadOnlyList<IReadOnlyDictionary<string, object?>>? rows) : IWmiReader
    {
        public IReadOnlyList<IReadOnlyDictionary<string, object?>>? Query(string wmiNamespace, string wqlQuery) => rows;
    }
}
