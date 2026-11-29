using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Storage;

public class ActionRepositoryTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static ActionRecord NewAction(Guid incidentId, DateTimeOffset at, ActionKind kind = ActionKind.QuarantineFile) =>
        new(Guid.NewGuid(), incidentId, kind, @"C:\a.exe", at, null, true, "ok", "{\"undo\":true}");

    [Fact]
    public async Task Add_ThenGet_RoundTrips()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new ActionRepository(temp.Db);
        var action = NewAction(Guid.NewGuid(), DateTimeOffset.UtcNow);

        await repo.AddAsync(action, Ct);

        Assert.Equal(action, await repo.GetAsync(action.Id, Ct));
        Assert.Null(await repo.GetAsync(Guid.NewGuid(), Ct));
    }

    [Fact]
    public async Task MarkUndone_WorksOnce()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new ActionRepository(temp.Db);
        var action = NewAction(Guid.NewGuid(), DateTimeOffset.UtcNow);
        await repo.AddAsync(action, Ct);
        var undoneAt = DateTimeOffset.UtcNow;

        Assert.True(await repo.MarkUndoneAsync(action.Id, undoneAt, Ct));
        Assert.False(await repo.MarkUndoneAsync(action.Id, undoneAt, Ct));
        Assert.False(await repo.MarkUndoneAsync(Guid.NewGuid(), undoneAt, Ct));
        Assert.Equal(undoneAt, (await repo.GetAsync(action.Id, Ct))!.UndoneAt);
    }

    [Fact]
    public async Task ListForIncident_ReturnsOnlyThatIncident_InChronologicalOrder()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new ActionRepository(temp.Db);
        var incident = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow;
        var later = NewAction(incident, start.AddMinutes(1), ActionKind.SuspendProcess);
        var earlier = NewAction(incident, start);
        await repo.AddAsync(later, Ct);
        await repo.AddAsync(earlier, Ct);
        await repo.AddAsync(NewAction(Guid.NewGuid(), start), Ct);

        var list = await repo.ListForIncidentAsync(incident, Ct);

        Assert.Equal(new[] { earlier.Id, later.Id }, list.Select(a => a.Id));
    }
}