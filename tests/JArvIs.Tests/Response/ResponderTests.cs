using JArvIs.Core.Models;
using JArvIs.Core.Storage;
using JArvIs.Decision.Safety;
using JArvIs.Response;
using JArvIs.Response.Safety;
using JArvIs.Tests.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace JArvIs.Tests.Response;

public class ResponderTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly Guid IncidentId = Guid.NewGuid();

    private const string SafeFile = @"C:\Users\bob\evil.exe";
    private const string ProcessTargetText = "pid:4321;start:2026-11-28T10:00:00.0000000+00:00";

    private sealed class Rig : IDisposable
    {
        private readonly TempDatabase _temp;

        public Rig(TempDatabase temp, IEnumerable<IActionHandler> handlers, params string[] disabledModules)
        {
            _temp = temp;
            Time = new ManualTimeProvider();
            Actions = new ActionRepository(temp.Db);
            Journal = new SqliteJournal(temp.Db);
            Cooldown = new ActionCooldown(Time);

            var checker = new PreconditionChecker(
                new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
                new FakeProcessResolver(new ProcessIdentity("evil", SafeFile)),
                Cooldown);

            Responder = new Responder(handlers, checker, Actions, Journal, new FakeModuleSwitch(disabledModules),
                Cooldown, Time, NullLogger<Responder>.Instance);
        }

        public ManualTimeProvider Time { get; }
        public ActionRepository Actions { get; }
        public SqliteJournal Journal { get; }
        public ActionCooldown Cooldown { get; }
        public Responder Responder { get; }

        public void Dispose() => _temp.Dispose();
    }

    private static async Task<Rig> NewRigAsync(IEnumerable<IActionHandler> handlers, params string[] disabledModules) =>
        new(await TestStorage.CreateMigratedAsync(), handlers, disabledModules);

    private static ResponseRequest Request(ActionKind kind, string target, bool confirmed = false) =>
        new(IncidentId, kind, target, "raison de test", confirmed);

    [Fact]
    public async Task DisabledModule_RefusesEverything()
    {
        var handler = new FakeActionHandler(ActionKind.QuarantineFile);
        using var rig = await NewRigAsync(new[] { handler }, "D10");

        var result = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, SafeFile), Ct);

        Assert.False(result.Success);
        Assert.Equal("module désactivé", result.Message);
        Assert.Empty(handler.Executed);
    }

    [Fact]
    public async Task KindWithoutHandler_IsReportedAsUnsupported()
    {
        using var rig = await NewRigAsync(Array.Empty<IActionHandler>());

        var result = await rig.Responder.ExecuteAsync(Request(ActionKind.SuspendProcess, ProcessTargetText), Ct);

        Assert.False(result.Success);
        Assert.Contains("non prise en charge", result.Message);
    }

    [Fact]
    public async Task ProtectedTarget_IsRefused_AndTheHandlerIsNeverCalled()
    {
        var handler = new FakeActionHandler(ActionKind.QuarantineFile);
        using var rig = await NewRigAsync(new[] { handler });

        var result = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, @"C:\Windows\System32\x.dll"), Ct);

        Assert.False(result.Success);
        Assert.Contains("protégée", result.Message);
        Assert.Empty(handler.Executed);
        Assert.Empty(await rig.Actions.ListForIncidentAsync(IncidentId, Ct));
    }

    [Fact]
    public async Task TerminateProcess_NeedsConfirmation_ThenRunsAndIsNotReversible()
    {
        var handler = new FakeActionHandler(ActionKind.TerminateProcess, undoDataJson: null);
        using var rig = await NewRigAsync(new[] { handler });

        var refused = await rig.Responder.ExecuteAsync(Request(ActionKind.TerminateProcess, ProcessTargetText), Ct);
        var done = await rig.Responder.ExecuteAsync(Request(ActionKind.TerminateProcess, ProcessTargetText, confirmed: true), Ct);
        var undo = await rig.Responder.UndoAsync(done.ActionId, Ct);

        Assert.False(refused.Success);
        Assert.True(done.Success);
        Assert.False(done.Reversible);
        Assert.False(undo.Success);
        Assert.Contains("relancé", undo.Message);
    }

    [Fact]
    public async Task SuccessfulAction_IsRecorded_Journaled_AndStartsTheCooldown()
    {
        var handler = new FakeActionHandler(ActionKind.QuarantineFile);
        using var rig = await NewRigAsync(new[] { handler });

        var first = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, SafeFile), Ct);
        var second = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, SafeFile), Ct);

        Assert.True(first.Success);
        Assert.True(first.Reversible);
        var row = Assert.Single(await rig.Actions.ListForIncidentAsync(IncidentId, Ct));
        Assert.Equal(first.ActionId, row.Id);
        Assert.True(row.Success);
        Assert.NotNull(row.UndoDataJson);
        Assert.Contains(await rig.Journal.QueryAsync(new JournalQuery(Category: "Response"), Ct),
            e => e.Level == "Info" && e.IncidentId == IncidentId);

        Assert.False(second.Success);
        Assert.Contains("récemment", second.Message);
        Assert.Single(handler.Executed);
    }

    [Fact]
    public async Task FailedAction_IsRecordedWithoutStartingTheCooldown()
    {
        var handler = new FakeActionHandler(ActionKind.QuarantineFile, succeeds: false);
        using var rig = await NewRigAsync(new[] { handler });

        var first = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, SafeFile), Ct);
        var second = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, SafeFile), Ct);

        Assert.False(first.Success);
        Assert.False(second.Success);
        Assert.Equal(2, handler.Executed.Count);
        var rows = await rig.Actions.ListForIncidentAsync(IncidentId, Ct);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.False(r.Success));
    }

    [Fact]
    public async Task Undo_CallsTheHandlerOnce_AndMarksTheActionUndone()
    {
        var handler = new FakeActionHandler(ActionKind.QuarantineFile);
        using var rig = await NewRigAsync(new[] { handler });
        var executed = await rig.Responder.ExecuteAsync(Request(ActionKind.QuarantineFile, SafeFile), Ct);

        var undo = await rig.Responder.UndoAsync(executed.ActionId, Ct);
        var again = await rig.Responder.UndoAsync(executed.ActionId, Ct);

        Assert.True(undo.Success);
        Assert.Single(handler.Undone);
        Assert.NotNull((await rig.Actions.GetAsync(executed.ActionId, Ct))!.UndoneAt);
        Assert.False(again.Success);
        Assert.Contains("déjà annulée", again.Message);
    }

    [Fact]
    public async Task Undo_OfAnActionWithoutUndoData_OrUnknownAction_Fails()
    {
        var handler = new FakeActionHandler(ActionKind.SuspendProcess, undoDataJson: null);
        using var rig = await NewRigAsync(new[] { handler });
        var executed = await rig.Responder.ExecuteAsync(Request(ActionKind.SuspendProcess, ProcessTargetText), Ct);

        var notReversible = await rig.Responder.UndoAsync(executed.ActionId, Ct);
        var unknown = await rig.Responder.UndoAsync(Guid.NewGuid(), Ct);

        Assert.False(notReversible.Success);
        Assert.Contains("réversible", notReversible.Message);
        Assert.False(unknown.Success);
        Assert.Contains("introuvable", unknown.Message);
        Assert.Empty(handler.Undone);
    }
}