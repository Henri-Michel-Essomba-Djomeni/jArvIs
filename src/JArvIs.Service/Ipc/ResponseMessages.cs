using JArvIs.Core.Models;

namespace JArvIs.Service.Ipc;

/// <summary>UserDecision (annexe F) : l'administrateur approuve ou refuse les actions proposées.</summary>
public sealed record UserDecisionRequest(Guid IncidentId, bool Approved, bool? TerminateProcess);

/// <summary>Notification IncidentOpened / IncidentUpdated.</summary>
public sealed record IncidentNotification(Guid IncidentId, int RiskScore, string Status);

/// <summary>Notification ActionExecuted : une action vient d'être tentée.</summary>
public sealed record ActionExecutedNotification(Guid IncidentId, ActionResult Action);

/// <summary>Notification ConfirmationRequired : le service attend la décision de l'administrateur.</summary>
public sealed record ConfirmationRequiredNotification(
    Guid IncidentId, int RiskScore, string Reasoning, IReadOnlyList<string> ProposedActions);

/// <summary>Notification StatusChanged : Protégé, Attention ou Menace.</summary>
public sealed record StatusChangedNotification(string State);
