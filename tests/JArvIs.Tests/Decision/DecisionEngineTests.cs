using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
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

    [Fact]
    public void ScoreAdjuster_AppliqueLajustementEtLecritDansLeReasoning()
    {
        var recent = new RecentEvents();
        var engine = new DecisionEngine(new RiskScorer(new ScoringWeights()),
            new ActionPlanner(new ActionCooldown()),
            new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
            new FakeProcessResolver(), recent, new FakeScoreAdjuster(6));

        var decision = engine.Decide(IncidentFor(@"C:\Users\bob\file.txt", null),
            new[] { TestFindings.New("D02-MINOR", Severity.Low, 0.5) }, new AutonomyConfig());

        Assert.Equal(14, decision.RiskScore);
        Assert.Contains("ajustement du modèle: +6", decision.Reasoning);
        Assert.StartsWith("Score 14", decision.Reasoning);
    }

    [Fact]
    public void ScoreAdjuster_EstBorneEntreMoins15EtPlus15()
    {
        var recent = new RecentEvents();
        var engineHigh = new DecisionEngine(new RiskScorer(new ScoringWeights()),
            new ActionPlanner(new ActionCooldown()),
            new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
            new FakeProcessResolver(), recent, new FakeScoreAdjuster(50));
        var engineLow = new DecisionEngine(new RiskScorer(new ScoringWeights()),
            new ActionPlanner(new ActionCooldown()),
            new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
            new FakeProcessResolver(), recent, new FakeScoreAdjuster(-50));

        var findings = new[] { TestFindings.New("D02-MINOR", Severity.Low, 0.5) }; // score de base 8
        var high = engineHigh.Decide(IncidentFor(@"C:\Users\bob\file.txt", null), findings, new AutonomyConfig());
        var low = engineLow.Decide(IncidentFor(@"C:\Users\bob\file.txt", null), findings, new AutonomyConfig());

        Assert.Equal(23, high.RiskScore);
        Assert.Equal(0, low.RiskScore);
        Assert.Contains("ajustement du modèle: +15", high.Reasoning);
        Assert.Contains("ajustement du modèle: -15", low.Reasoning);
    }

    [Fact]
    public void ScoreAdjuster_NeDescendPasSous70SiFindingCritiqueDeConfianceElevee()
    {
        var recent = new RecentEvents();
        var engine = new DecisionEngine(new RiskScorer(new ScoringWeights()),
            new ActionPlanner(new ActionCooldown()),
            new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
            new FakeProcessResolver(), recent, new FakeScoreAdjuster(-15));

        var decision = engine.Decide(IncidentFor(@"C:\Users\bob\file.txt", null),
            new[] { TestFindings.New("D01-YARA-EICAR", Severity.Critical, 1.0) }, new AutonomyConfig());

        Assert.Equal(70, decision.RiskScore);
        Assert.StartsWith("Score 70", decision.Reasoning);
    }

    [Fact]
    public void ScoreAdjuster_NeForcePasLePlancherSansFindingCritiqueDeConfianceElevee()
    {
        var recent = new RecentEvents();
        var engine = new DecisionEngine(new RiskScorer(new ScoringWeights()),
            new ActionPlanner(new ActionCooldown()),
            new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
            new FakeProcessResolver(), recent, new FakeScoreAdjuster(-15));

        var decision = engine.Decide(IncidentFor(@"C:\Users\bob\file.txt", null),
            new[] { TestFindings.New("D01-YARA-EICAR", Severity.Critical, 0.8) }, new AutonomyConfig());

        Assert.Equal(53, decision.RiskScore); // 68 - 15
    }

    private sealed class FakeScoreAdjuster(int adjustment) : IScoreAdjuster
    {
        public int Adjust(Incident incident, IReadOnlyList<Finding> findings, int currentScore) => adjustment;
    }
}