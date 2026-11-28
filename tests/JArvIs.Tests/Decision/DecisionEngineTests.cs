using JArvIs.Core.Bus;
using JArvIs.Core.Models;
using JArvIs.Decision;
using JArvIs.Decision.Planning;
using JArvIs.Decision.Safety;
using JArvIs.Decision.Scoring;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Decision;

public class DecisionEngineTests
{
    private static DecisionEngine CreateEngine(RecentEvents recent, IProcessResolver? resolver = null) =>
        new(new RiskScorer(new ScoringWeights()),
            new ActionPlanner(new ActionCooldown()),
            new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
            resolver ?? new FakeProcessResolver(),
            recent);

    private static SecurityEvent Connection(int pid, string remote) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, "D03.Network", "ConnectionOpened", pid, null, null,
            new Dictionary<string, string> { ["RemoteAddress"] = remote });

    private static Incident IncidentFor(string? path, int? pid, params SecurityEvent[] events) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, events.Select(e => e.Id).ToList(), Array.Empty<Guid>(), path, pid);

    [Fact]
    public void HighScore_WithPublicConnection_PlansTheThreeReversibleActions()
    {
        var recent = new RecentEvents();
        var events = new[] { Connection(1234, "8.8.8.8"), Connection(1234, "192.168.1.5"), Connection(999, "1.1.1.1") };
        foreach (var e in events) recent.Add(e);
        var engine = CreateEngine(recent,
            new FakeProcessResolver(new ProcessIdentity("evil", @"C:\Users\bob\Downloads\evil.exe")));
        var incident = IncidentFor(@"C:\Users\bob\Downloads\evil.exe", 1234, events);

        var decision = engine.Decide(incident, new[] { TestFindings.New("D01-YARA-EICAR", Severity.Critical, 1.0) },
            new AutonomyConfig());

        Assert.Equal(85, decision.RiskScore);
        Assert.Equal(new[] { ActionKind.SuspendProcess, ActionKind.BlockConnection, ActionKind.QuarantineFile }, decision.Actions);
        Assert.False(decision.RequiresUserConfirmation);
        Assert.StartsWith("Score 85", decision.Reasoning);
    }

    [Fact]
    public void ProtectedFile_GivesAskUserOnly()
    {
        var engine = CreateEngine(new RecentEvents());
        var incident = IncidentFor(@"C:\Windows\System32\evil.dll", null);

        var decision = engine.Decide(incident, new[] { TestFindings.New("D01-YARA-EICAR", Severity.Critical, 1.0) },
            new AutonomyConfig());

        Assert.Equal(new[] { ActionKind.AskUser }, decision.Actions);
        Assert.True(decision.RequiresUserConfirmation);
    }

    [Fact]
    public void ProtectedProcess_GivesAskUserOnly()
    {
        var engine = CreateEngine(new RecentEvents(),
            new FakeProcessResolver(new ProcessIdentity("svchost", @"C:\Windows\System32\svchost.exe")));
        var incident = IncidentFor(null, 777);

        var decision = engine.Decide(incident, new[] { TestFindings.New("D02-INJECTION", Severity.Critical, 1.0) },
            new AutonomyConfig());

        Assert.Equal(new[] { ActionKind.AskUser }, decision.Actions);
    }

    [Fact]
    public void LowScore_OnlyObserves()
    {
        var engine = CreateEngine(new RecentEvents());
        var incident = IncidentFor(@"C:\Users\bob\file.txt", null);

        var decision = engine.Decide(incident, new[] { TestFindings.New("D02-MINOR", Severity.Low, 0.5) },
            new AutonomyConfig());

        Assert.Equal(8, decision.RiskScore);
        Assert.Equal(new[] { ActionKind.Observe }, decision.Actions);
    }
}