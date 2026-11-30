using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;
using DecisionModel = JArvIs.Core.Models.Decision;

namespace JArvIs.Tests.Storage;

public class IncidentRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static Incident NewIncident() =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, Array.Empty<Guid>(), Array.Empty<Guid>(), @"C:\Users\bob\evil.exe", 1234);

    private static Finding NewFinding(SecurityEvent securityEvent) =>
        new(Guid.NewGuid(), securityEvent.Id, "D01-YARA-EICAR", Severity.High, 0.9, "résumé");

    [Fact]
    public async Task Incident_RoundTrip_WithFindingsEventsDecisionAndActions()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var time = new ManualTimeProvider();
        var incidents = new IncidentRepository(temp.Db, time);
        var actions = new ActionRepository(temp.Db);

        var incident = NewIncident();
        var e1 = TestEvents.New();
        var e2 = TestEvents.New("FileModified");
        var f1 = NewFinding(e1);
        var f2 = NewFinding(e2);
        var decision = new DecisionModel(incident.Id, 85,
            new[] { ActionKind.SuspendProcess, ActionKind.QuarantineFile }, false, "Score 85 : test.");

        await incidents.UpsertAsync(incident, 85, IncidentStatus.Open, StorageJson.Serialize(decision), Ct);
        await incidents.AddEventAsync(e1, Ct);
        await incidents.AddEventAsync(e2, Ct);
        await incidents.AddEventAsync(e1, Ct);   // doublon : ignoré
        await incidents.AddFindingAsync(f1, incident.Id, Ct);
        await incidents.AddFindingAsync(f2, incident.Id, Ct);
        await actions.AddAsync(new ActionRecord(Guid.NewGuid(), incident.Id, ActionKind.QuarantineFile,
            incident.SubjectPath!, time.GetUtcNow(), null, true, "ok", "{\"x\":1}"), Ct);

        var record = await incidents.GetAsync(incident.Id, Ct);
        var report = await incidents.GetReportAsync(incident.Id, Ct);

        Assert.NotNull(record);
        Assert.Equal(85, record.RiskScore);
        Assert.Equal(IncidentStatus.Open, record.Status);
        Assert.Equal(incident.SubjectPath, record.Incident.SubjectPath);
        Assert.Equal(1234, record.Incident.SubjectProcessId);
        Assert.Equal(incident.OpenedAt, record.Incident.OpenedAt);
        Assert.Equal(new[] { f1.Id, f2.Id }.Order(), record.Incident.FindingIds.Order());
        Assert.Equal(new[] { e1.Id, e2.Id }.Order(), record.Incident.EventIds.Order());

        Assert.NotNull(report);
        Assert.Equal(new[] { e1.Id, e2.Id }.Order(), report.Events.Select(e => e.Id).Order());
        Assert.Equal(new[] { f1.Id, f2.Id }.Order(), report.Findings.Select(f => f.Id).Order());
        Assert.Equal(Severity.High, report.Findings[0].Severity);
        Assert.Equal(decision.Reasoning, report.Decision.Reasoning);
        Assert.Equal(decision.Actions, report.Decision.Actions);
        var action = Assert.Single(report.Actions);
        Assert.True(action.Success);
        Assert.True(action.Reversible);
    }

    [Fact]
    public async Task Upsert_ClosingSetsClosedAt_AndReopeningClearsIt()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var incidents = new IncidentRepository(temp.Db, new ManualTimeProvider());
        var incident = NewIncident();

        await incidents.UpsertAsync(incident, 10, IncidentStatus.Open, null, Ct);
        Assert.Null((await incidents.GetAsync(incident.Id, Ct))!.ClosedAt);

        await incidents.UpsertAsync(incident, 10, IncidentStatus.Closed, null, Ct);
        Assert.NotNull((await incidents.GetAsync(incident.Id, Ct))!.ClosedAt);

        await incidents.UpsertAsync(incident, 10, IncidentStatus.Open, null, Ct);
        Assert.Null((await incidents.GetAsync(incident.Id, Ct))!.ClosedAt);
    }

    [Fact]
    public async Task Upsert_WithUnknownStatus_Throws()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var incidents = new IncidentRepository(temp.Db, new ManualTimeProvider());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            incidents.UpsertAsync(NewIncident(), 10, "inconnu", null, Ct));
    }

    [Fact]
    public async Task List_FiltersByStatus_OrdersByUpdateDescending_AndRespectsLimit()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var time = new ManualTimeProvider();
        var incidents = new IncidentRepository(temp.Db, time);
        var first = NewIncident();
        var second = NewIncident();
        var third = NewIncident();

        await incidents.UpsertAsync(first, 10, IncidentStatus.Open, null, Ct);
        time.Advance(TimeSpan.FromMinutes(1));
        await incidents.UpsertAsync(second, 20, IncidentStatus.Pending, null, Ct);
        time.Advance(TimeSpan.FromMinutes(1));
        await incidents.UpsertAsync(third, 30, IncidentStatus.Open, null, Ct);

        var all = await incidents.ListAsync(null, 10, Ct);
        var open = await incidents.ListAsync(IncidentStatus.Open, 10, Ct);
        var limited = await incidents.ListAsync(null, 1, Ct);

        Assert.Equal(new[] { third.Id, second.Id, first.Id }, all.Select(r => r.Incident.Id));
        Assert.Equal(new[] { third.Id, first.Id }, open.Select(r => r.Incident.Id));
        Assert.Equal(third.Id, Assert.Single(limited).Incident.Id);
    }

    [Fact]
    public async Task AddFinding_Twice_AttachesItToTheIncident()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var incidents = new IncidentRepository(temp.Db, new ManualTimeProvider());
        var incident = NewIncident();
        var e = TestEvents.New();
        var finding = NewFinding(e);
        await incidents.UpsertAsync(incident, 50, IncidentStatus.Open, null, Ct);
        await incidents.AddEventAsync(e, Ct);

        await incidents.AddFindingAsync(finding, null, Ct);
        Assert.Empty((await incidents.GetAsync(incident.Id, Ct))!.Incident.FindingIds);

        await incidents.AddFindingAsync(finding, incident.Id, Ct);
        Assert.Equal(finding.Id, Assert.Single((await incidents.GetAsync(incident.Id, Ct))!.Incident.FindingIds));
    }

    [Fact]
    public async Task Get_UnknownIncident_ReturnsNull()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var incidents = new IncidentRepository(temp.Db, new ManualTimeProvider());

        Assert.Null(await incidents.GetAsync(Guid.NewGuid(), Ct));
        Assert.Null(await incidents.GetReportAsync(Guid.NewGuid(), Ct));
    }
}