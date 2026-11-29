using JArvIs.Core.Models;
using JArvIs.Detection.D08;
using JArvIs.Detection.D08.Checks;
using JArvIs.Detection.D08.Sources;

namespace JArvIs.Tests.Detection.D08;

public sealed class UpdatesCheckTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("11/10/2026")]
    [InlineData("2026-11-10")]
    [InlineData("10/11/2026")]
    [InlineData("20261110120000.000000+000")]
    public async Task RunAsync_RecentDateInMultipleFormats_ReturnsPass(string installedOn)
    {
        var wmi = new FakeWmiReader([
            new Dictionary<string, object?> { ["InstalledOn"] = "01/01/2025" },
            new Dictionary<string, object?> { ["InstalledOn"] = installedOn }
        ]);

        var result = await new UpdatesCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal("D08-UPDATES", result.Id);
        Assert.Equal(AuditStatus.Pass, result.Status);
    }

    [Fact]
    public async Task RunAsync_OldUpdate_ReturnsWarnMedium()
    {
        var wmi = new FakeWmiReader([
            new Dictionary<string, object?> { ["InstalledOn"] = FixedNow.AddDays(-75).UtcDateTime }
        ]);

        var result = await new UpdatesCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Warn, result.Status);
        Assert.Equal(Severity.Medium, result.Severity);
    }

    [Fact]
    public async Task RunAsync_UnparseableDate_ReturnsUnknown()
    {
        var wmi = new FakeWmiReader([
            new Dictionary<string, object?> { ["InstalledOn"] = "date-illisible-xyz" },
            new Dictionary<string, object?> { ["InstalledOn"] = null }
        ]);

        var result = await new UpdatesCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

        Assert.Equal(AuditStatus.Unknown, result.Status);
    }

    [Fact]
    public async Task RunAsync_NoUpdatesFound_ReturnsUnknown()
    {
        var wmi = new FakeWmiReader(null);
        var result = await new UpdatesCheck(wmi, new FixedTimeProvider(FixedNow)).RunAsync(CancellationToken.None);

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
