using JArvIs.Core.Bus;
using JArvIs.Core.Models;
using JArvIs.Core.Paths;
using JArvIs.Core.Storage;
using JArvIs.Decision;
using JArvIs.Decision.Config;
using JArvIs.Decision.Planning;
using JArvIs.Decision.Safety;
using JArvIs.Decision.Scoring;
using JArvIs.Service.Workers;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class DecisionWorkerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;
        private readonly TempRoot _root = new();

        public Rig(TempDatabase temp)
        {
            _temp = temp;
            var paths = new JArvIsPaths(_root.Path);
            paths.EnsureCreated(applyPermissions: false);

            Time = new ManualTimeProvider();
            Bus = new EventBus();
            Incidents = new IncidentRepository(temp.Db, Time);
            Journal = new SqliteJournal(temp.Db);

            var engine = new DecisionEngine(
                new RiskScorer(new ScoringWeights()),
                new ActionPlanner(new ActionCooldown()),
                new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
                new FakeProcessResolver(new ProcessIdentity("evil", @"C:\Users\bob\evil.exe")),
                new RecentEvents());

            Worker = new DecisionWorker(Bus, Incidents, engine,
                new AutonomyConfigProvider(paths, NullLogger<AutonomyConfigProvider>.Instance),
                Journal, Time, NullLogger<DecisionWorker>.Instance);
        }

        public ManualTimeProvider Time { get; }
        public EventBus Bus { get; }
        public IncidentRepository Incidents { get; }
        public SqliteJournal Journal { get; }
        public DecisionWorker Worker { get; }

        // Ce que fera le CorrelationWorker (13.5) : incident, événement, finding.
        public async Task<Incident> SeedAsync(string path, int pid, Severity severity)
        {
            var securityEvent = TestEvents.New();
            var finding = new Finding(Guid.NewGuid(), securityEvent.Id, "D01-YARA-EICAR", severity, 1.0, "EICAR");
            var incident = new Incident(Guid.NewGuid(), Time.GetUtcNow(), new[] { securityEvent.Id },
                new[] { finding.Id }, path, pid);

            await Incidents.UpsertAsync(incident, 0, IncidentStatus.Open, null, Ct);
            await Incidents.AddEventAsync(securityEvent, Ct);
            await Incidents.AddFindingAsync(finding, incident.Id, Ct);
            return incident;
        }

        public async Task<DecisionResult> ReadDecisionAsync()
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return await Bus.Decisions.Reader.ReadAsync(cts.Token);
        }

        public void Dispose()
        {
            Worker.Dispose();
            _root.Dispose();
            _temp.Dispose();
        }
    }

    private static async Task<Rig> NewRigAsync() => new(await TestStorage.CreateMigratedAsync());

    [Fact]
    public async Task CriticalFinding_IsDecided_Persisted_Journaled_AndPublished()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(@"C:\Users\bob\evil.exe", 1234, Severity.Critical);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Incidents.Writer.WriteAsync(incident, Ct);
        var result = await rig.ReadDecisionAsync();
        await rig.Worker.StopAsync(Ct);

        Assert.Equal(85, result.Decision.RiskScore);
        Assert.Equal(new[] { ActionKind.SuspendProcess, ActionKind.QuarantineFile }, result.Decision.Actions);
        Assert.False(result.Decision.RequiresUserConfirmation);

        var record = await rig.Incidents.GetAsync(incident.Id, Ct);
        Assert.Equal(85, record!.RiskScore);
        Assert.Equal(IncidentStatus.Open, record.Status);
        Assert.Contains("Score 85", record.DecisionJson);

        var entry = Assert.Single(await rig.Journal.QueryAsync(new JournalQuery(Category: "Decision"), Ct));
        Assert.Equal(incident.Id, entry.IncidentId);
        Assert.Equal("Warning", entry.Level);
    }

    [Fact]
    public async Task ProtectedTarget_AsksTheUser_AndMarksTheIncidentPending()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(@"C:\Windows\System32\evil.dll", 1234, Severity.Critical);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Incidents.Writer.WriteAsync(incident, Ct);
        var result = await rig.ReadDecisionAsync();
        await rig.Worker.StopAsync(Ct);

        Assert.Equal(new[] { ActionKind.AskUser }, result.Decision.Actions);
        Assert.True(result.Decision.RequiresUserConfirmation);
        Assert.Equal(IncidentStatus.Pending, (await rig.Incidents.GetAsync(incident.Id, Ct))!.Status);
    }

    [Fact]
    public async Task UnknownIncident_IsSkipped_AndTheNextOneIsStillProcessed()
    {
        using var rig = await NewRigAsync();
        var unknown = new Incident(Guid.NewGuid(), rig.Time.GetUtcNow(), Array.Empty<Guid>(), Array.Empty<Guid>(), null, null);
        var valid = await rig.SeedAsync(@"C:\Users\bob\evil.exe", 1234, Severity.Critical);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Incidents.Writer.WriteAsync(unknown, Ct);
        await rig.Bus.Incidents.Writer.WriteAsync(valid, Ct);
        var result = await rig.ReadDecisionAsync();
        await rig.Worker.StopAsync(Ct);

        Assert.Equal(valid.Id, result.Incident.Id);
    }

    [Fact]
    public async Task ContainedIncident_KeepsItsStatus()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(@"C:\Users\bob\evil.exe", 1234, Severity.Critical);
        await rig.Incidents.UpsertAsync(incident, 0, IncidentStatus.Contained, null, Ct);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Incidents.Writer.WriteAsync(incident, Ct);
        await rig.ReadDecisionAsync();
        await rig.Worker.StopAsync(Ct);

        Assert.Equal(IncidentStatus.Contained, (await rig.Incidents.GetAsync(incident.Id, Ct))!.Status);
    }
}