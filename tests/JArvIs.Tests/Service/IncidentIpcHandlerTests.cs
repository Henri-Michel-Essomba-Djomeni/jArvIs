using System.Text.Json;
using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Service.Ipc;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Service;

public class IncidentIpcHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;

        public Rig(TempDatabase temp)
        {
            _temp = temp;
            Incidents = new IncidentRepository(temp.Db, new ManualTimeProvider());
            Journal = new SqliteJournal(temp.Db);
            Handler = new IncidentIpcHandler(Incidents, Journal);
        }

        public IncidentRepository Incidents { get; }
        public SqliteJournal Journal { get; }
        public IncidentIpcHandler Handler { get; }

        public async Task<Incident> SeedAsync(string status, int score)
        {
            var incident = new Incident(Guid.NewGuid(), DateTimeOffset.UtcNow, Array.Empty<Guid>(), Array.Empty<Guid>(),
                @"C:\Users\bob\evil.exe", 1234);
            await Incidents.UpsertAsync(incident, score, status, null, Ct);
            return incident;
        }

        public void Dispose() => _temp.Dispose();
    }

    private static async Task<Rig> NewRigAsync() => new(await TestStorage.CreateMigratedAsync());

    [Fact]
    public async Task GetIncidents_ReturnsSummaries_AndFiltersByStatus()
    {
        using var rig = await NewRigAsync();
        var pending = await rig.SeedAsync(IncidentStatus.Pending, 55);
        await rig.SeedAsync(IncidentStatus.Open, 10);

        var all = Assert.IsType<List<IncidentSummary>>(await rig.Handler.HandleAsync("GetIncidents", default, Ct));
        var filtered = Assert.IsType<List<IncidentSummary>>(
            await rig.Handler.HandleAsync("GetIncidents", TestJson.Parse("{\"status\":\"pending\"}"), Ct));

        Assert.Equal(2, all.Count);
        var summary = Assert.Single(filtered);
        Assert.Equal(pending.Id, summary.Id);
        Assert.Equal(55, summary.RiskScore);
        Assert.Equal(IncidentStatus.Pending, summary.Status);
        Assert.Equal(@"C:\Users\bob\evil.exe", summary.SubjectPath);
        Assert.Equal(1234, summary.SubjectPid);
    }

    [Fact]
    public async Task GetIncidentReport_ReturnsTheReport_AndNotFoundForUnknownIds()
    {
        using var rig = await NewRigAsync();
        var incident = await rig.SeedAsync(IncidentStatus.Open, 85);
        var securityEvent = TestEvents.New();
        var finding = new Finding(Guid.NewGuid(), securityEvent.Id, "D01-YARA-EICAR", Severity.Critical, 1.0, "EICAR");
        await rig.Incidents.AddEventAsync(securityEvent, Ct);
        await rig.Incidents.AddFindingAsync(finding, incident.Id, Ct);

        var report = Assert.IsType<IncidentReport>(await rig.Handler.HandleAsync(
            "GetIncidentReport", TestJson.Parse($"{{\"incidentId\":\"{incident.Id}\"}}"), Ct));
        var missing = await Assert.ThrowsAsync<IpcException>(() => rig.Handler.HandleAsync(
            "GetIncidentReport", TestJson.Parse($"{{\"incidentId\":\"{Guid.NewGuid()}\"}}"), Ct));

        Assert.Equal(finding.Id, Assert.Single(report.Findings).Id);
        Assert.Equal(securityEvent.Id, Assert.Single(report.Events).Id);
        Assert.Equal("not_found", missing.Code);
    }

    [Fact]
    public async Task GetIncidentReport_WithoutPayload_IsABadRequest()
    {
        using var rig = await NewRigAsync();

        var error = await Assert.ThrowsAsync<IpcException>(() => rig.Handler.HandleAsync("GetIncidentReport", default, Ct));

        Assert.Equal("bad_request", error.Code);
    }

    [Fact]
    public async Task GetJournal_FiltersByCategory_AndRespectsTheLimit()
    {
        using var rig = await NewRigAsync();
        var start = DateTimeOffset.UtcNow;
        await rig.Journal.AppendAsync(new JournalEntry(Guid.NewGuid(), start, "Info", "Decision", "a", null, null), Ct);
        await rig.Journal.AppendAsync(new JournalEntry(Guid.NewGuid(), start.AddSeconds(1), "Info", "Decision", "b", null, null), Ct);
        await rig.Journal.AppendAsync(new JournalEntry(Guid.NewGuid(), start.AddSeconds(2), "Info", "Response", "c", null, null), Ct);

        var decisions = Assert.IsAssignableFrom<IReadOnlyList<JournalEntry>>(
            await rig.Handler.HandleAsync("GetJournal", TestJson.Parse("{\"category\":\"Decision\"}"), Ct));
        var limited = Assert.IsAssignableFrom<IReadOnlyList<JournalEntry>>(
            await rig.Handler.HandleAsync("GetJournal", TestJson.Parse("{\"limit\":1}"), Ct));

        Assert.Equal(2, decisions.Count);
        Assert.Equal("c", Assert.Single(limited).Message);
    }

    [Fact]
    public async Task ReadMessages_AreOpenToAllUsers()
    {
        using var rig = await NewRigAsync();

        Assert.All(rig.Handler.MessageTypes, type => Assert.False(rig.Handler.RequiresAdmin(type)));
    }
}