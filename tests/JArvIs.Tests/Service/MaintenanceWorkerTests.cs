using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response;
using JArvIs.Response.Network;
using JArvIs.Response.Safety;
using JArvIs.Service.Workers;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Service;

public class MaintenanceWorkerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static ActionRecord BlockAction(Guid incidentId, DateTimeOffset executedAt) =>
        new(Guid.NewGuid(), incidentId, ActionKind.BlockConnection, "8.8.8.8", executedAt, null, true, "ok", "{\"rule\":\"x\"}");

    [Fact]
    public async Task Worker_LiftsFirewallBlocksOlderThan24Hours_AndKeepsTheRecentOnes()
    {
        using var temp = await TestStorage.CreateMigratedAsync();
        var time = new ManualTimeProvider();
        var actions = new ActionRepository(temp.Db);
        var runner = new FakeProcessRunner();
        var cooldown = new ActionCooldown(time);
        var responder = new Responder(
            new IActionHandler[] { new FirewallHandler(new FirewallController(runner)) },
            new PreconditionChecker(
                new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
                new FakeProcessResolver(), cooldown),
            actions, new SqliteJournal(temp.Db), new FakeModuleSwitch(), cooldown, time,
            NullLogger<Responder>.Instance);

        var incident = Guid.NewGuid();
        var old = BlockAction(incident, time.GetUtcNow().AddHours(-25));
        var recent = BlockAction(incident, time.GetUtcNow().AddHours(-1));
        await actions.AddAsync(old, Ct);
        await actions.AddAsync(recent, Ct);

        using var worker = new MaintenanceWorker(new MaintenanceRepository(temp.Db), actions, responder, time,
            NullLogger<MaintenanceWorker>.Instance);
        await worker.StartAsync(Ct);

        // Le worker travaille en arrière-plan dès le démarrage : on attend le résultat, au plus 10 s.
        for (var i = 0; i < 200 && (await actions.GetAsync(old.Id, Ct))!.UndoneAt is null; i++)
            await Task.Delay(50, Ct);
        await worker.StopAsync(Ct);

        Assert.NotNull((await actions.GetAsync(old.Id, Ct))!.UndoneAt);
        Assert.Null((await actions.GetAsync(recent.Id, Ct))!.UndoneAt);
        var call = Assert.Single(runner.Calls, c => c.Arguments.Contains("delete"));
        Assert.Contains($"name=jArvIs-block-{old.Id}", call.Arguments);
    }
}