using JArvIs.Core.Ipc;
using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Service.Ipc;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Service;

public class QuarantineIpcHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static QuarantineRecord NewRecord(Guid? incidentId, DateTimeOffset at) =>
        new(Guid.NewGuid(), incidentId, @"C:\Users\bob\evil.exe", new string('a', 64), @"C:\q\x.jqr", at, null);

    [Fact]
    public async Task GetQuarantine_HidesRestoredItemsUnlessAsked()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repository = new QuarantineRepository(temp.Db);
        var handler = new QuarantineIpcHandler(repository, new FakeResponder());
        var active = NewRecord(Guid.NewGuid(), DateTimeOffset.UtcNow);
        var restored = NewRecord(null, DateTimeOffset.UtcNow.AddMinutes(-5));
        await repository.AddAsync(active, Ct);
        await repository.AddAsync(restored, Ct);
        await repository.MarkRestoredAsync(restored.Id, DateTimeOffset.UtcNow, Ct);

        var visible = Assert.IsType<List<QuarantineItem>>(await handler.HandleAsync("GetQuarantine", default, Ct));
        var all = Assert.IsType<List<QuarantineItem>>(
            await handler.HandleAsync("GetQuarantine", TestJson.Parse("{\"includeRestored\":true}"), Ct));

        Assert.Equal(active.Id, Assert.Single(visible).Id);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task RestoreQuarantine_AsksTheResponderToRestore_WithConfirmation()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var repository = new QuarantineRepository(temp.Db);
        var responder = new FakeResponder();
        var handler = new QuarantineIpcHandler(repository, responder);
        var incidentId = Guid.NewGuid();
        var record = NewRecord(incidentId, DateTimeOffset.UtcNow);
        await repository.AddAsync(record, Ct);

        var result = Assert.IsType<ActionResult>(await handler.HandleAsync(
            "RestoreQuarantine", TestJson.Parse($"{{\"id\":\"{record.Id}\"}}"), Ct));

        Assert.True(result.Success);
        var request = Assert.Single(responder.Requests);
        Assert.Equal(ActionKind.Restore, request.Kind);
        Assert.Equal(record.Id.ToString(), request.Target);
        Assert.Equal(incidentId, request.IncidentId);
        Assert.True(request.ConfirmedByUser);
    }

    [Fact]
    public async Task RestoreQuarantine_OfAnUnknownEntry_FailsWithoutCallingTheResponder()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var responder = new FakeResponder();
        var handler = new QuarantineIpcHandler(new QuarantineRepository(temp.Db), responder);

        var result = Assert.IsType<ActionResult>(await handler.HandleAsync(
            "RestoreQuarantine", TestJson.Parse($"{{\"id\":\"{Guid.NewGuid()}\"}}"), Ct));

        Assert.False(result.Success);
        Assert.Contains("introuvable", result.Message);
        Assert.Empty(responder.Requests);
    }

    [Fact]
    public async Task OnlyRestoreRequiresAdministratorRights()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var handler = new QuarantineIpcHandler(new QuarantineRepository(temp.Db), new FakeResponder());

        Assert.False(handler.RequiresAdmin("GetQuarantine"));
        Assert.True(handler.RequiresAdmin("RestoreQuarantine"));
    }
}