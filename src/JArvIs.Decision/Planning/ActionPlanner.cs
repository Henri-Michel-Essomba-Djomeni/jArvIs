using JArvIs.Core.Models;
using JArvIs.Decision.Safety;

namespace JArvIs.Decision.Planning;

/// <summary>Tableau du 10.4. TerminateProcess n'est jamais planifiée : seul l'utilisateur peut la demander.</summary>
public sealed class ActionPlanner
{
    private readonly ActionCooldown _cooldown;

    public ActionPlanner(ActionCooldown cooldown) => _cooldown = cooldown;

    public PlanOutcome Plan(int score, IncidentTargets targets, AutonomyConfig config)
    {
        if (score < config.ObserveBelow)
            return new PlanOutcome(new[] { ActionKind.Observe }, false, PlanMode.Observe);

        // Une cible protégée ne reçoit jamais d'action, quel que soit le score.
        if (targets.HasProtectedTarget)
            return new PlanOutcome(new[] { ActionKind.AskUser }, true, PlanMode.ProtectedTarget);

        var proposals = Proposals(targets).ToList();
        var autoAct = score >= config.AutoActFrom && config.AllowAutoActions;

        if (!autoAct)
        {
            var asked = new List<ActionKind> { ActionKind.AskUser };
            asked.AddRange(proposals.Select(p => p.Kind));
            return new PlanOutcome(asked, true, PlanMode.AskUser);
        }

        // Rien à faire seul : l'utilisateur doit quand même savoir qu'un incident grave existe.
        if (proposals.Count == 0)
            return new PlanOutcome(new[] { ActionKind.AskUser }, true, PlanMode.AskUser);

        var fresh = proposals
            .Where(p => p.Targets.Any(t => !_cooldown.IsActive(p.Kind, t)))
            .Select(p => p.Kind)
            .ToList();

        return fresh.Count == 0
            ? new PlanOutcome(new[] { ActionKind.Observe }, false, PlanMode.CoolingDown)
            : new PlanOutcome(fresh, false, PlanMode.AutoAct);
    }

    // Actions réversibles, dans l'ordre du dossier.
    private static IEnumerable<(ActionKind Kind, IReadOnlyList<string> Targets)> Proposals(IncidentTargets targets)
    {
        if (targets.ProcessId is { } pid)
            yield return (ActionKind.SuspendProcess, new[] { $"pid:{pid}" });
        if (targets.PublicAddresses.Count > 0)
            yield return (ActionKind.BlockConnection, targets.PublicAddresses);
        if (!string.IsNullOrEmpty(targets.FilePath))
            yield return (ActionKind.QuarantineFile, new[] { targets.FilePath });
    }
}