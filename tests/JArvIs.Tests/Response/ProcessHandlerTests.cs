using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response;
using JArvIs.Response.Processes;
using JArvIs.Response.Safety;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Response;

public class ProcessHandlerTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly Guid IncidentId = Guid.NewGuid();

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;

        public Rig(TempDatabase temp)
        {
            _temp = temp;
            var time = new ManualTimeProvider();
            var cooldown = new ActionCooldown(time);
            var checker = new PreconditionChecker(
                new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
                new FakeProcessResolver(new ProcessIdentity("ping", @"C:\Windows\System32\PING.EXE")),
                cooldown);

            Responder = new Responder(new IActionHandler[] { new ProcessHandler(new ProcessController()) }, checker,
                new ActionRepository(temp.Db), new SqliteJournal(temp.Db), new FakeModuleSwitch(), cooldown, time,
                NullLogger<Responder>.Instance);
        }

        public Responder Responder { get; }

        public void Dispose() => _temp.Dispose();
    }

    private static async Task<Rig> NewRigAsync() => new(await TestStorage.CreateMigratedAsync());

    private static ResponseRequest Request(ActionKind kind, string target, bool confirmed = false) =>
        new(IncidentId, kind, target, "test", confirmed);

    [Fact]
    public async Task Responder_SuspendsARealProcess_ThenUndoResumesIt()
    {
        using var rig = await NewRigAsync();
        using var child = new ChildProcess();
        Assert.True(await child.WaitForLinesAsync(2, TimeSpan.FromSeconds(10)));

        var suspended = await rig.Responder.ExecuteAsync(Request(ActionKind.SuspendProcess, child.Target), Ct);
        await Task.Delay(500, CancellationToken.None);
        var frozenAt = child.Lines;
        await Task.Delay(2500, CancellationToken.None);

        Assert.True(suspended.Success, suspended.Message);
        Assert.True(suspended.Reversible);
        Assert.Equal(frozenAt, child.Lines);

        var undone = await rig.Responder.UndoAsync(suspended.ActionId, Ct);

        Assert.True(undone.Success, undone.Message);
        Assert.True(await child.WaitForLinesAsync(frozenAt + 1, TimeSpan.FromSeconds(10)), "le processus n'a pas repris");
    }

    [Fact]
    public async Task Responder_TerminatesOnlyWithConfirmation_AndTheActionCannotBeUndone()
    {
        using var rig = await NewRigAsync();
        using var child = new ChildProcess();
        Assert.True(await child.WaitForLinesAsync(1, TimeSpan.FromSeconds(10)));

        var refused = await rig.Responder.ExecuteAsync(Request(ActionKind.TerminateProcess, child.Target), Ct);
        Assert.False(refused.Success);
        Assert.False(child.HasExited);

        var done = await rig.Responder.ExecuteAsync(Request(ActionKind.TerminateProcess, child.Target, confirmed: true), Ct);
        child.WaitForExit();

        Assert.True(done.Success, done.Message);
        Assert.False(done.Reversible);
        Assert.True(child.HasExited);

        var undo = await rig.Responder.UndoAsync(done.ActionId, Ct);
        Assert.False(undo.Success);
        Assert.Contains("relancé", undo.Message);
    }

    [Fact]
    public async Task TargetWithoutStartDate_IsRefusedByTheHandler()
    {
        var handler = new ProcessHandler(new ProcessController());

        var result = await handler.ExecuteAsync(Guid.NewGuid(), Request(ActionKind.SuspendProcess, "pid:123"), Ct);

        Assert.False(result.Success);
        Assert.Contains("incomplète", result.Message);
    }
}