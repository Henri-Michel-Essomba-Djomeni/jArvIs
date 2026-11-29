using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response;
using JArvIs.Response.Network;
using JArvIs.Response.Safety;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Response;

public class FirewallHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly Guid IncidentId = Guid.NewGuid();

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;

        public Rig(TempDatabase temp, FakeProcessRunner runner)
        {
            _temp = temp;
            Runner = runner;
            var time = new ManualTimeProvider();
            var cooldown = new ActionCooldown(time);
            var checker = new PreconditionChecker(
                new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
                new FakeProcessResolver(), cooldown);

            Actions = new ActionRepository(temp.Db);
            Responder = new Responder(new IActionHandler[] { new FirewallHandler(new FirewallController(runner)) },
                checker, Actions, new SqliteJournal(temp.Db), new FakeModuleSwitch(), cooldown, time,
                NullLogger<Responder>.Instance);
        }

        public FakeProcessRunner Runner { get; }
        public ActionRepository Actions { get; }
        public Responder Responder { get; }

        public void Dispose() => _temp.Dispose();
    }

    private static async Task<Rig> NewRigAsync(FakeProcessRunner? runner = null) =>
        new(await TestStorage.CreateMigratedAsync(), runner ?? new FakeProcessRunner());

    private static ResponseRequest Block(string address) =>
        new(IncidentId, ActionKind.BlockConnection, address, "test", false);

    [Fact]
    public async Task LocalAddress_IsRefused_BeforeNetshIsEverRun()
    {
        using var rig = await NewRigAsync();

        var result = await rig.Responder.ExecuteAsync(Block("192.168.1.5"), Ct);

        Assert.False(result.Success);
        Assert.Contains("locale", result.Message);
        Assert.Empty(rig.Runner.Calls);
    }

    [Fact]
    public async Task PublicAddress_IsBlocked_ThenUndoRemovesTheRule_AndTheCooldownStopsRepeats()
    {
        using var rig = await NewRigAsync();

        var blocked = await rig.Responder.ExecuteAsync(Block("8.8.8.8"), Ct);
        var repeated = await rig.Responder.ExecuteAsync(Block("8.8.8.8"), Ct);

        Assert.True(blocked.Success);
        Assert.True(blocked.Reversible);
        var ruleName = $"name=jArvIs-block-{blocked.ActionId}";
        var add = Assert.Single(rig.Runner.Calls);
        Assert.Contains(ruleName, add.Arguments);
        Assert.Contains("remoteip=8.8.8.8", add.Arguments);
        Assert.False(repeated.Success);

        var undone = await rig.Responder.UndoAsync(blocked.ActionId, Ct);

        Assert.True(undone.Success);
        Assert.Equal(2, rig.Runner.Calls.Count);
        Assert.Contains("delete", rig.Runner.Calls[1].Arguments);
        Assert.Contains(ruleName, rig.Runner.Calls[1].Arguments);
        Assert.NotNull((await rig.Actions.GetAsync(blocked.ActionId, Ct))!.UndoneAt);
    }

    [Fact]
    public async Task NetshFailure_IsRecordedAsAFailedAction_WithoutCooldown()
    {
        var runner = new FakeProcessRunner(_ => new ProcessOutput(1, "", "accès refusé"));
        using var rig = await NewRigAsync(runner);

        var first = await rig.Responder.ExecuteAsync(Block("8.8.8.8"), Ct);
        var second = await rig.Responder.ExecuteAsync(Block("8.8.8.8"), Ct);

        Assert.False(first.Success);
        Assert.False(second.Success);
        Assert.Equal(2, runner.Calls.Count);
        var rows = await rig.Actions.ListForIncidentAsync(IncidentId, Ct);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.False(r.Success));
    }
}