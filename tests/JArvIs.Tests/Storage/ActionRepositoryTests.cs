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

    [Fact]
    public async Task ListUndoable_ReturnsOnlyOldReversibleActiveActionsOfThatKind()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repo = new ActionRepository(temp.Db);
        var incident = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var old = NewAction(incident, now.AddHours(-25), ActionKind.BlockConnection);
        var recent = NewAction(incident, now.AddHours(-1), ActionKind.BlockConnection);
        var otherKind = NewAction(incident, now.AddHours(-25), ActionKind.QuarantineFile);
        var undone = NewAction(incident, now.AddHours(-26), ActionKind.BlockConnection);
        var notReversible = NewAction(incident, now.AddHours(-27), ActionKind.BlockConnection) with { UndoDataJson = null };
        foreach (var action in new[] { old, recent, otherKind, undone, notReversible })
            await repo.AddAsync(action, Ct);
        await repo.MarkUndoneAsync(undone.Id, now, Ct);

        var list = await repo.ListUndoableAsync(ActionKind.BlockConnection, now.AddHours(-24), Ct);

        Assert.Equal(old.Id, Assert.Single(list).Id);
    }

}