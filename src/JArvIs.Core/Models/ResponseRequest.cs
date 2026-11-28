namespace JArvIs.Core.Models;

public sealed record ResponseRequest(
    Guid IncidentId, ActionKind Kind, string Target, string Reason, bool ConfirmedByUser);