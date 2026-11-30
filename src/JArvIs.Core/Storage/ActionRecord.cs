using JArvIs.Core.Models;

namespace JArvIs.Core.Storage;

public sealed record ActionRecord(
    Guid Id, Guid IncidentId, ActionKind Kind, string Target, DateTimeOffset ExecutedAt,
    DateTimeOffset? UndoneAt, bool Success, string Message, string? UndoDataJson);