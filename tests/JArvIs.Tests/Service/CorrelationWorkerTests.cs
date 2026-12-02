using JArvIs.Core.Bus;
using JArvIs.Core.Contracts;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Service.Workers;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class CorrelationWorkerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class FakeCorrelator : ICorrelator
    {
        private readonly Func<Finding, SecurityEvent?, Incident?> _correlate;

        public FakeCorrelator(Func<Finding, SecurityEvent?, Incident?> correlate) => _correlate = correlate;

        public List<(Finding Finding, SecurityEvent? Event)> Calls { get; } = new();

        public Incident? Correlate(Finding finding, SecurityEvent? triggeringEvent)
        {
            Calls.Add((finding, triggeringEvent));
            return _correlate(finding, triggeringEvent);
        }
    }

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;

        public Rig(TempDatabase temp, ICorrelator correlator)
        {
            _temp = temp;
            Time = new ManualTimeProvider();
            Bus = new EventBus();
            Recent = new RecentEvents();
            Incidents = new IncidentRepository(temp.Db, Time);
            Worker = new CorrelationWorker(Bus, Recent, correlator, Incidents,
                NullLogger<CorrelationWorker>.Instance);
        }

        public ManualTimeProvider Time { get; }
        public EventBus Bus { get; }
        public RecentEvents Recent { get; }
        public IncidentRepository Incidents { get; }
        public CorrelationWorker Worker { get; }

        public void Dispose()
        {
            Worker.Dispose();
            _temp.Dispose();
        }
    }

    private static async Task<(Rig Rig, FakeCorrelator Correlator)> NewRigAsync(
        Func<Finding, SecurityEvent?, Incident?> correlate)
    {
        var temp = await TestStorage.CreateMigratedAsync();
        var correlator = new FakeCorrelator(correlate);
        return (new Rig(temp, correlator), correlator);
    }

    private static async Task<Incident> ReadIncidentAsync(EventBus bus)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        return await bus.Incidents.Reader.ReadAsync(cts.Token);
    }

    [Fact(Timeout = 60_000)]
    public async Task NewIncident_IsPersisted_EventAndFindingLinked_AndPublished()
    {
        var securityEvent = TestEvents.New();
        var finding = new Finding(Guid.NewGuid(), securityEvent.Id, "D01-YARA-EICAR", Severity.Critical, 1.0, "EICAR");
        var incident = new Incident(Guid.NewGuid(), DateTimeOffset.UtcNow, new[] { securityEvent.Id },
            new[] { finding.Id }, @"C:\evil.exe", 1234);

        var (rig, correlator) = await NewRigAsync((_, _) => incident);
        using var scope = rig;
        rig.Recent.Add(securityEvent);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Findings.Writer.WriteAsync(finding, Ct);
        var published = await ReadIncidentAsync(rig.Bus);
        await rig.Worker.StopAsync(Ct);

        Assert.Equal(incident.Id, published.Id);
        var call = Assert.Single(correlator.Calls);
        Assert.Equal(securityEvent.Id, call.Event?.Id);

        var record = await rig.Incidents.GetAsync(incident.Id, Ct);
        Assert.NotNull(record);
        Assert.Equal(IncidentStatus.Open, record.Status);
        Assert.Equal(0, record.RiskScore);

        var report = await rig.Incidents.GetReportAsync(incident.Id, Ct);
        Assert.NotNull(report);
        Assert.Single(report.Events);
        var reportFinding = Assert.Single(report.Findings);
        Assert.Equal(finding.Id, reportFinding.Id);
    }

    [Fact(Timeout = 60_000)]
    public async Task NullCorrelation_StillStoresFinding_WithoutIncidentId_AndPublishesNothing()
    {
        var securityEvent = TestEvents.New();
        var finding = new Finding(Guid.NewGuid(), securityEvent.Id, "D08-AUDIT", Severity.Info, 0.5, "audit");

        var (rig, _) = await NewRigAsync((_, _) => null);
        using var scope = rig;
        rig.Recent.Add(securityEvent);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Findings.Writer.WriteAsync(finding, Ct);
        await Task.Delay(300, Ct);
        await rig.Worker.StopAsync(Ct);

        Assert.False(rig.Bus.Incidents.Reader.TryRead(out _));
        Assert.Empty(await rig.Incidents.ListAsync(null, 100, Ct));
    }

    [Fact(Timeout = 60_000)]
    public async Task MissingTriggeringEvent_PassesNullToCorrelator()
    {
        var finding = new Finding(Guid.NewGuid(), Guid.NewGuid(), "D01-YARA-EICAR", Severity.Critical, 1.0, "EICAR");
        var (rig, correlator) = await NewRigAsync((_, _) => null);
        using var scope = rig;

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Findings.Writer.WriteAsync(finding, Ct);
        await Task.Delay(300, Ct);
        await rig.Worker.StopAsync(Ct);

        var call = Assert.Single(correlator.Calls);
        Assert.Null(call.Event);
        Assert.Equal(finding.Id, call.Finding.Id);
    }

    [Fact(Timeout = 60_000)]
    public async Task ExistingIncident_IsNotRecreated_ButStillPublished()
    {
        var securityEvent = TestEvents.New();
        var finding = new Finding(Guid.NewGuid(), securityEvent.Id, "D01-YARA-EICAR", Severity.Critical, 1.0, "EICAR");
        var incident = new Incident(Guid.NewGuid(), DateTimeOffset.UtcNow, new[] { securityEvent.Id },
            new[] { finding.Id }, @"C:\evil.exe", 1234);

        var (rig, _) = await NewRigAsync((_, _) => incident);
        using var scope = rig;
        rig.Recent.Add(securityEvent);
        await rig.Incidents.UpsertAsync(incident, 12, IncidentStatus.Contained, "{\"k\":1}", Ct);

        await rig.Worker.StartAsync(Ct);
        await rig.Bus.Findings.Writer.WriteAsync(finding, Ct);
        var published = await ReadIncidentAsync(rig.Bus);
        await rig.Worker.StopAsync(Ct);

        Assert.Equal(incident.Id, published.Id);
        var record = await rig.Incidents.GetAsync(incident.Id, Ct);
        Assert.NotNull(record);
        Assert.Equal(IncidentStatus.Contained, record.Status); // pas écrasé
        Assert.Equal(12, record.RiskScore);
    }
}
