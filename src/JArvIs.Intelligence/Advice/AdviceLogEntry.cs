namespace JArvIs.Intelligence.Advice;

/// <summary>Entrée d'historique d'un conseil affiché, lu ou ignoré.</summary>
public sealed record AdviceLogEntry(
    string AdviceId,
    DateTimeOffset TimestampUtc,
    AdviceStatus Status);
