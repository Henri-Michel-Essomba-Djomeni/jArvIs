using JArvIs.Core.Models;
using JArvIs.Decision.Safety;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Decision;

public class ActionCooldownTests
{
    [Fact]
    public void Action_IsBlockedForTenMinutes_ThenAllowedAgain()
    {
        var time = new ManualTimeProvider();
        var cooldown = new ActionCooldown(time);

        Assert.False(cooldown.IsActive(ActionKind.QuarantineFile, @"C:\a.exe"));

        cooldown.Record(ActionKind.QuarantineFile, @"C:\a.exe");
        time.Advance(TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(59));
        Assert.True(cooldown.IsActive(ActionKind.QuarantineFile, @"C:\a.exe"));

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.False(cooldown.IsActive(ActionKind.QuarantineFile, @"C:\a.exe"));
    }

    [Fact]
    public void ProcessTarget_IgnoresTheStartTimestampSuffix()
    {
        var cooldown = new ActionCooldown(new ManualTimeProvider());

        cooldown.Record(ActionKind.SuspendProcess, "pid:42;start:2026-11-28T10:00:00Z");

        Assert.True(cooldown.IsActive(ActionKind.SuspendProcess, "pid:42"));
        Assert.False(cooldown.IsActive(ActionKind.SuspendProcess, "pid:43"));
        Assert.False(cooldown.IsActive(ActionKind.BlockConnection, "pid:42"));
    }
}