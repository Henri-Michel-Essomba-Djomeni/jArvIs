using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class SqliteJournalTests
{
    private static JournalEntry Entry(
        string category = "Test", Guid? incidentId = null, DateTimeOffset? timestamp = null, string? dataJson = null) =>
        new(Guid.NewGuid(), timestamp ?? DateTimeOffset.UtcNow, "Info", category, "message", incidentId, dataJson);

    private static async Task<SqliteJournal> NewJournalAsync(TempDatabase temp)
    {
        await new Migrator(temp.Db).MigrateAsync(CancellationToken.None);
        return new SqliteJournal(temp.Db);
    }

    [Fact]
    public async Task Append_ThenQuery_RoundTripsTheEntry()
    {
        using var temp = new TempDatabase();
        var journal = await NewJournalAsync(temp);
        var entry = Entry(incidentId: Guid.NewGuid(), dataJson: "{\"a\":1}");

        await journal.AppendAsync(entry, CancellationToken.None);
        var found = await journal.QueryAsync(new JournalQuery(), CancellationToken.None);

        Assert.Single(found);
        Assert.Equal(entry, found[0]);
    }

    [Fact]
    public async Task Query_FiltersAndOrdersNewestFirst_AndRespectsLimit()
    {
        using var temp = new TempDatabase();
        var journal = await NewJournalAsync(temp);
        var incident = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow;

        var first = Entry("A", timestamp: start);
        var second = Entry("B", incident, start.AddSeconds(1));
        var third = Entry("A", timestamp: start.AddSeconds(2));
        foreach (var e in new[] { first, second, third })
            await journal.AppendAsync(e, CancellationToken.None);

        var all = await journal.QueryAsync(new JournalQuery(), CancellationToken.None);
        var byCategory = await journal.QueryAsync(new JournalQuery(Category: "A"), CancellationToken.None);
        var byIncident = await journal.QueryAsync(new JournalQuery(IncidentId: incident), CancellationToken.None);
        var since = await journal.QueryAsync(new JournalQuery(Since: start.AddSeconds(1)), CancellationToken.None);
        var limited = await journal.QueryAsync(new JournalQuery(Limit: 1), CancellationToken.None);

        Assert.Equal(new[] { third.Id, second.Id, first.Id }, all.Select(e => e.Id));
        Assert.Equal(2, byCategory.Count);
        Assert.Equal(second.Id, Assert.Single(byIncident).Id);
        Assert.Equal(2, since.Count);
        Assert.Equal(third.Id, Assert.Single(limited).Id);
    }

    [Fact]
    public async Task Append_1000ConcurrentWrites_NoLockError()
    {
        using var temp = new TempDatabase();
        var journal = await NewJournalAsync(temp);

        await Task.WhenAll(Enumerable.Range(0, 1000)
            .Select(_ => journal.AppendAsync(Entry(), CancellationToken.None)));

        var stored = await journal.QueryAsync(new JournalQuery(Limit: 2000), CancellationToken.None);
        Assert.Equal(1000, stored.Count);
    }
}