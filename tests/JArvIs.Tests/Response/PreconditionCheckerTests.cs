using JArvIs.Core.Models;
using JArvIs.Decision.Safety;
using JArvIs.Response.Safety;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Response;

public class PreconditionCheckerTests
{
    private static PreconditionChecker Create(ActionCooldown? cooldown = null, IProcessResolver? resolver = null) => new(
        new ProtectedTargets(@"C:\Windows", new[] { @"C:\ProgramData\jArvIs" }, ownProcessId: -1),
        resolver ?? new FakeProcessResolver(new ProcessIdentity("evil", @"C:\Users\bob\evil.exe")),
        cooldown ?? new ActionCooldown(new ManualTimeProvider()));

    private static ResponseRequest Request(ActionKind kind, string target, bool confirmed = false) =>
        new(Guid.NewGuid(), kind, target, "raison de test", confirmed);

    [Theory]
    [InlineData("192.168.1.5", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("pas-une-ip", false)]
    [InlineData("8.8.8.8", true)]
    public void BlockConnection_RefusesLocalAndInvalidAddresses(string target, bool allowed) =>
        Assert.Equal(allowed, Create().Check(Request(ActionKind.BlockConnection, target)).Allowed);

    [Fact]
    public void ProtectedFile_IsRefused_NormalFileIsAllowed()
    {
        var checker = Create();

        Assert.False(checker.Check(Request(ActionKind.QuarantineFile, @"C:\Windows\System32\x.dll")).Allowed);
        Assert.True(checker.Check(Request(ActionKind.QuarantineFile, @"C:\Users\bob\evil.exe")).Allowed);
    }

    [Fact]
    public void ProtectedProcess_IsRefused()
    {
        var checker = Create(resolver: new FakeProcessResolver(
            new ProcessIdentity("svchost", @"C:\Windows\System32\svchost.exe")));

        var result = checker.Check(Request(ActionKind.SuspendProcess, "pid:1234;start:2026-11-28T10:00:00.0000000+00:00"));

        Assert.False(result.Allowed);
        Assert.Contains("protégée", result.Reason);
    }

    [Fact]
    public void InvalidProcessTarget_IsRefused() =>
        Assert.False(Create().Check(Request(ActionKind.SuspendProcess, "n'importe quoi")).Allowed);

    [Fact]
    public void TerminateProcess_RequiresTheUsersConfirmation()
    {
        var checker = Create();
        const string target = "pid:1234;start:2026-11-28T10:00:00.0000000+00:00";

        Assert.False(checker.Check(Request(ActionKind.TerminateProcess, target)).Allowed);
        Assert.True(checker.Check(Request(ActionKind.TerminateProcess, target, confirmed: true)).Allowed);
    }

    [Fact]
    public void ActiveCooldown_RefusesTheSameActionOnTheSameTarget()
    {
        var cooldown = new ActionCooldown(new ManualTimeProvider());
        var checker = Create(cooldown);
        cooldown.Record(ActionKind.QuarantineFile, @"C:\Users\bob\evil.exe");

        Assert.False(checker.Check(Request(ActionKind.QuarantineFile, @"C:\Users\bob\evil.exe")).Allowed);
        Assert.True(checker.Check(Request(ActionKind.QuarantineFile, @"C:\Users\bob\other.exe")).Allowed);
    }

    [Fact]
    public void Restore_IsAlwaysAllowed_ObserveAndAskUserAreNotExecutable()
    {
        var checker = Create();

        Assert.True(checker.Check(Request(ActionKind.Restore, Guid.NewGuid().ToString())).Allowed);
        Assert.False(checker.Check(Request(ActionKind.Observe, "x")).Allowed);
        Assert.False(checker.Check(Request(ActionKind.AskUser, "x")).Allowed);
    }
}