using JArvIs.Core.Models;
using JArvIs.Decision.Planning;
using JArvIs.Decision.Safety;
using JArvIs.Tests.Helpers;

namespace JArvIs.Tests.Decision;

public class ActionPlannerTests
{
    private const string FilePath = @"C:\Users\bob\Downloads\evil.exe";

    private static readonly ActionKind[] AllThree =
        { ActionKind.SuspendProcess, ActionKind.BlockConnection, ActionKind.QuarantineFile };

    private static IncidentTargets Targets(bool isProtected = false) =>
        new(1234, FilePath, new[] { "8.8.8.8" }, isProtected);

    private static PlanOutcome Plan(int score, AutonomyConfig? config = null, ActionCooldown? cooldown = null,
        bool isProtected = false) =>
        new ActionPlanner(cooldown ?? new ActionCooldown()).Plan(score, Targets(isProtected), config ?? new AutonomyConfig());

    [Theory]
    [InlineData(0)]
    [InlineData(39)]
    public void BelowObserveThreshold_OnlyObserves(int score)
    {
        var outcome = Plan(score);

        Assert.Equal(new[] { ActionKind.Observe }, outcome.Actions);
        Assert.False(outcome.RequiresUserConfirmation);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(69)]
    public void AskBand_AsksUserThenListsProposedActions(int score)
    {
        var outcome = Plan(score);

        Assert.Equal(AllThree.Prepend(ActionKind.AskUser), outcome.Actions);
        Assert.True(outcome.RequiresUserConfirmation);
    }

    [Theory]
    [InlineData(70)]
    [InlineData(100)]
    public void AutoBand_ActsWithReversibleActionsOnly(int score)
    {
        var outcome = Plan(score);

        Assert.Equal(AllThree, outcome.Actions);
        Assert.False(outcome.RequiresUserConfirmation);
        Assert.DoesNotContain(ActionKind.TerminateProcess, outcome.Actions);
    }

    [Fact]
    public void AutoActionsDisabled_StillAsksAt85()
    {
        var outcome = Plan(85, new AutonomyConfig(AllowAutoActions: false));

        Assert.Equal(ActionKind.AskUser, outcome.Actions[0]);
        Assert.True(outcome.RequiresUserConfirmation);
    }

    [Fact]
    public void ProtectedTarget_GivesAskUserWhateverTheScore()
    {
        var outcome = Plan(95, isProtected: true);

        Assert.Equal(new[] { ActionKind.AskUser }, outcome.Actions);
        Assert.True(outcome.RequiresUserConfirmation);
    }

    [Fact]
    public void Cooldown_BlocksTheSecondActionWithinTenMinutes()
    {
        var time = new ManualTimeProvider();
        var cooldown = new ActionCooldown(time);
        var planner = new ActionPlanner(cooldown);
        var config = new AutonomyConfig();

        var first = planner.Plan(90, Targets(), config);
        foreach (var (kind, target) in new[]
                 {
                     (ActionKind.SuspendProcess, "pid:1234"),
                     (ActionKind.BlockConnection, "8.8.8.8"),
                     (ActionKind.QuarantineFile, FilePath)
                 })
            cooldown.Record(kind, target);

        time.Advance(TimeSpan.FromMinutes(9));
        var second = planner.Plan(90, Targets(), config);
        time.Advance(TimeSpan.FromMinutes(2));
        var third = planner.Plan(90, Targets(), config);

        Assert.Equal(AllThree, first.Actions);
        Assert.Equal(new[] { ActionKind.Observe }, second.Actions);
        Assert.Equal(AllThree, third.Actions);
    }
}