using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class MaintenanceRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static Incident NewIncident() =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, Array.Empty<Guid>(), Array.Empty<Guid>(), null, null);

    private static Finding NewFinding(SecurityEvent securityEvent) =>
        new(Guid.NewGuid(), securityEvent.Id, "D01-X", Severity.High, 0.9, "résumé");

    private static Task<List<Guid>> EventIdsAsync(TempDatabase temp) =>
        temp.Db.ReadAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id FROM events";
            var ids = new List<Guid>();
            await using var reader = await cmd.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct)) ids.Add(Guid.Parse(reader.GetString(0)));
            return ids;
        }, Ct);

    [Fact]
    public async Task Purge_RemovesWhatIsTooOld_AndKeepsTheRest()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var time = new ManualTimeProvider();
        var now = time.GetUtcNow();
        var incidents = new IncidentRepository(temp.Db, time);
        var actions = new ActionRepository(temp.Db);
        var journal = new SqliteJournal(temp.Db);

        // Journal : un vieux, un récent.
        await journal.AppendAsync(new JournalEntry(Guid.NewGuid(), now.AddDays(-31), "Info", "Test", "vieux", null, null), Ct);
        var recentEntry = new JournalEntry(Guid.NewGuid(), now.AddDays(-1), "Info", "Test", "récent", null, null);
        await journal.AppendAsync(recentEntry, Ct);

        // Événements libres : un vieux, un récent.
        var oldEvent = TestEvents.New() with { Timestamp = now.AddDays(-31) };
        var newEvent = TestEvents.New() with { Timestamp = now.AddDays(-1) };
        await incidents.AddEventAsync(oldEvent, Ct);
        await incidents.AddEventAsync(newEvent, Ct);

        // Incident ouvert : son vieil événement est conservé.
        var open = NewIncident();
        var openEvent = TestEvents.New() with { Timestamp = now.AddDays(-40) };
        await incidents.UpsertAsync(open, 50, IncidentStatus.Open, null, Ct);
        await incidents.AddEventAsync(openEvent, Ct);
        await incidents.AddFindingAsync(NewFinding(openEvent), open.Id, Ct);

        // Incident clos depuis 91 jours : supprimé avec ses findings, actions et événements.
        var closedOld = NewIncident();
        var closedOldEvent = TestEvents.New() with { Timestamp = now.AddDays(-95) };
        time.Advance(TimeSpan.FromDays(-91));
        await incidents.UpsertAsync(closedOld, 50, IncidentStatus.Closed, null, Ct);
        time.Advance(TimeSpan.FromDays(91));
        await incidents.AddEventAsync(closedOldEvent, Ct);
        await incidents.AddFindingAsync(NewFinding(closedOldEvent), closedOld.Id, Ct);
        await actions.AddAsync(new ActionRecord(Guid.NewGuid(), closedOld.Id, ActionKind.QuarantineFile,
            "x", now.AddDays(-91), null, true, "ok", null), Ct);

        // Incident clos depuis 10 jours : conservé.
        var closedRecent = NewIncident();
        time.Advance(TimeSpan.FromDays(-10));
        await incidents.UpsertAsync(closedRecent, 50, IncidentStatus.Closed, null, Ct);
        time.Advance(TimeSpan.FromDays(10));

        var result = await new MaintenanceRepository(temp.Db).PurgeAsync(now, Ct);

        Assert.Equal(new PurgeResult(1, 2, 1), result);

        var remainingJournal = await journal.QueryAsync(new JournalQuery(), Ct);
        Assert.Equal(recentEntry.Id, Assert.Single(remainingJournal).Id);

        var remainingEvents = await EventIdsAsync(temp);
        Assert.Contains(newEvent.Id, remainingEvents);
        Assert.Contains(openEvent.Id, remainingEvents);
        Assert.DoesNotContain(oldEvent.Id, remainingEvents);
        Assert.DoesNotContain(closedOldEvent.Id, remainingEvents);

        Assert.Null(await incidents.GetAsync(closedOld.Id, Ct));
        Assert.Empty(await actions.ListForIncidentAsync(closedOld.Id, Ct));
        Assert.NotNull(await incidents.GetAsync(closedRecent.Id, Ct));
        Assert.NotNull(await incidents.GetAsync(open.Id, Ct));
    }

    [Fact]
    public async Task Purge_OnEmptyDatabase_DeletesNothing()
    {
        using var temp = await TestStorage.CreateMigratedAsync();

        var result = await new MaintenanceRepository(temp.Db).PurgeAsync(DateTimeOffset.UtcNow, Ct);

        Assert.Equal(new PurgeResult(0, 0, 0), result);
    }
}