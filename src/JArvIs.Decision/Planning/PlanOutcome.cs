using JArvIs.Core.Models;

namespace JArvIs.Decision.Planning;

public sealed record PlanOutcome(IReadOnlyList<ActionKind> Actions, bool RequiresUserConfirmation, PlanMode Mode);