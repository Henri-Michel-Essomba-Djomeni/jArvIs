using JArvIs.Core.Models;
using JArvIs.Intelligence.Correlation;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Intelligence.Correlation;

public class CorrelatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = T0;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static Correlator NewCorrelator(ProcessTree? tree = null, TimeProvider? clock = null) =>
        new(tree ?? new ProcessTree(), NullLogger<Correlator>.Instance, clock);

    private static SecurityEvent Event(int? pid, string? path = null, string? sha256 = null,
        string kind = "ProcessStarted") => new(
        Guid.NewGuid(), T0, "Test.Source", kind, pid, path, sha256, new Dictionary<string, string>());

    private static Finding Find(SecurityEvent e, string ruleId = "D02-PROC-TEST", Severity severity = Severity.High) =>
        new(Guid.NewGuid(), e.Id, ruleId, severity, 0.9, "test");

    private static Incident Correlate(Correlator c, SecurityEvent e, string ruleId = "D02-PROC-TEST",
        Severity severity = Severity.High)
    {
        var incident = c.Correlate(Find(e, ruleId, severity), e);
        Assert.NotNull(incident);
        return incident!;
    }

    [Fact]
    public void ThreeFindingsOnSameProcess_GiveOneIncident()
    {
        var c = NewCorrelator();

        var first = Correlate(c, Event(100));
        Correlate(c, Event(100, kind: "ConnectionOpened"), "D03-NET-TEST");
        var third = Correlate(c, Event(100, kind: "FileModified"), "D06-MASS-MODIFY");

        Assert.Equal(first.Id, third.Id);
        Assert.Equal(3, third.FindingIds.Count);
        Assert.Equal(3, third.EventIds.Count);
    }

    [Fact]
    public void FindingOnChildProcess_JoinsParentIncident()
    {
        var tree = new ProcessTree();
        tree.OnProcessStarted(100, 4, T0, "parent.exe");
        tree.OnProcessStarted(200, 100, T0.AddSeconds(1), "child.exe");
        var c = NewCorrelator(tree);

        var parent = Correlate(c, Event(100));
        var child = Correlate(c, Event(200));

        Assert.Equal(parent.Id, child.Id);
    }

    [Fact]
    public void InfoFindingAlone_ReturnsNull()
    {
        var c = NewCorrelator();
        var e = Event(100);

        Assert.Null(c.Correlate(Find(e, "D01-TRUST-MSSIGNED", Severity.Info), e));
    }

    [Fact]
    public void D08FindingAlone_ReturnsNull()
    {
        var c = NewCorrelator();
        var e = Event(null, kind: "AuditRequested");

        Assert.Null(c.Correlate(Find(e, "D08-FIREWALL", Severity.High), e));
    }

    [Fact]
    public void InfoFinding_AfterOpenIncident_AttachesToIt()
    {
        var c = NewCorrelator();
        var opened = Correlate(c, Event(100));

        var attached = Correlate(c, Event(100, kind: "FileModified"), "D01-TRUST-MSSIGNED", Severity.Info);

        Assert.Equal(opened.Id, attached.Id);
    }

    [Fact]
    public void SamePathFromTwoEvents_GivesOneIncident()
    {
        var c = NewCorrelator();

        var first = Correlate(c, Event(null, @"C:\Temp\evil.exe", kind: "ScanRequested"), "D01-HEUR-TEST");
        var second = Correlate(c, Event(null, @"c:\temp\EVIL.exe", kind: "FileCreated"), "D02-FILE-TEST");

        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public void DifferentPathAndProcess_GiveTwoIncidents()
    {
        var c = NewCorrelator();

        var first = Correlate(c, Event(100, @"C:\Temp\a.exe"));
        var second = Correlate(c, Event(200, @"C:\Temp\b.exe"));

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void SameSha256_JoinsExistingIncident()
    {
        var c = NewCorrelator();

        var first = Correlate(c, Event(100, @"C:\Temp\a.exe", "abc123"));
        var second = Correlate(c, Event(200, @"C:\Temp\copy.exe", "ABC123"));

        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public void RegistryRunKeyPointingToIncidentExecutable_JoinsIncident()
    {
        var c = NewCorrelator();

        var opened = Correlate(c, Event(100, @"C:\Data\doc.txt", kind: "FileModified"));
        Correlate(c, Event(100, @"C:\Temp\evil.exe", kind: "ProcessStarted"));
        var registry = Correlate(c, Event(null, @"C:\Temp\evil.exe", kind: "RegistryValueSet"), "D02-REG-RUN");

        Assert.Equal(opened.Id, registry.Id);
    }

    [Fact]
    public void ElevenMinutesLater_SameProcessOpensNewIncident()
    {
        var clock = new ManualClock();
        var c = NewCorrelator(clock: clock);

        var first = Correlate(c, Event(100));
        clock.Now = T0.AddMinutes(11);
        var second = Correlate(c, Event(100));

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void ReusedPid_NewerParentIsNotAnAncestor()
    {
        var tree = new ProcessTree();
        tree.OnProcessStarted(200, 100, T0, "child.exe");
        tree.OnProcessStarted(100, 4, T0.AddMinutes(1), "reused-pid.exe");
        var c = NewCorrelator(tree);

        var parent = Correlate(c, Event(100));
        var child = Correlate(c, Event(200));

        Assert.NotEqual(parent.Id, child.Id);
    }

    [Fact]
    public void JoiningEvent_CompletesMissingSubject()
    {
        var c = NewCorrelator();

        Correlate(c, Event(null, @"C:\Temp\evil.exe", kind: "ScanRequested"), "D01-HEUR-TEST");
        var joined = Correlate(c, Event(100, @"C:\Temp\evil.exe"));

        Assert.Equal(100, joined.SubjectProcessId);
    }

    [Fact]
    public void NullTriggeringEvent_ReturnsNull()
    {
        var c = NewCorrelator();
        var e = Event(100);

        Assert.Null(c.Correlate(Find(e), null));
    }
}
