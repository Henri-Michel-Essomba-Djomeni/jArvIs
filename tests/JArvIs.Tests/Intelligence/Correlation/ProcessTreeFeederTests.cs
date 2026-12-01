using JArvIs.Core.Models;
using JArvIs.Intelligence.Correlation;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Correlation;

public class ProcessTreeFeederTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private static SecurityEvent Started(int pid, int parentPid, DateTimeOffset start, string path = "app.exe") => new(
        Guid.NewGuid(), start, "D02.Process", "ProcessStarted", pid, path, null,
        new Dictionary<string, string>
        {
            ["ParentProcessId"] = parentPid.ToString(),
            ["StartTimeUtc"] = start.ToString("O"),
            ["IsSystem"] = "false"
        });

    private static SecurityEvent Exited(int pid) => new(
        Guid.NewGuid(), T0, "D02.Process", "ProcessExited", pid, null, null,
        new Dictionary<string, string>());

    private static ProcessTreeFeeder NewFeeder(ProcessTree tree) =>
        new(tree, NullLogger<ProcessTreeFeeder>.Instance);

    [Fact]
    public void ModuleCode_IsIntel()
    {
        Assert.Equal("INTEL", NewFeeder(new ProcessTree()).ModuleCode);
    }

    [Fact]
    public void Handles_OnlyProcessStartedAndExited()
    {
        var feeder = NewFeeder(new ProcessTree());

        Assert.True(feeder.Handles(Started(1, 0, T0)));
        Assert.True(feeder.Handles(Exited(1)));
        Assert.False(feeder.Handles(TestEvents.New("FileCreated")));
    }

    [Fact]
    public async Task AnalyzeAsync_ProcessStarted_FeedsTree_AndReturnsNoFinding()
    {
        var tree = new ProcessTree();
        var feeder = NewFeeder(tree);

        var findings = await feeder.AnalyzeAsync(Started(200, 100, T0, "child.exe"), CancellationToken.None);

        Assert.Empty(findings);
        var node = tree.Get(200);
        Assert.NotNull(node);
        Assert.Equal(100, node!.ParentPid);
        Assert.Equal("child.exe", node.Path);
        Assert.Equal(T0, node.StartTimeUtc);
    }

    [Fact]
    public async Task AnalyzeAsync_ProcessExited_KeepsNodeForCorrelation()
    {
        var tree = new ProcessTree();
        var feeder = NewFeeder(tree);
        await feeder.AnalyzeAsync(Started(100, 4, T0), CancellationToken.None);
        await feeder.AnalyzeAsync(Started(200, 100, T0.AddSeconds(1)), CancellationToken.None);

        await feeder.AnalyzeAsync(Exited(100), CancellationToken.None);

        Assert.True(tree.IsDescendant(200, 100));
    }

    [Fact]
    public async Task AnalyzeAsync_MissingData_DoesNotThrow_AndUsesDefaults()
    {
        var tree = new ProcessTree();
        var feeder = NewFeeder(tree);
        var e = new SecurityEvent(Guid.NewGuid(), T0, "D02.Process", "ProcessStarted", 300, "x.exe", null,
            new Dictionary<string, string>());

        var findings = await feeder.AnalyzeAsync(e, CancellationToken.None);

        Assert.Empty(findings);
        Assert.Equal(-1, tree.Get(300)!.ParentPid);
        Assert.Equal(T0, tree.Get(300)!.StartTimeUtc);
    }
}
