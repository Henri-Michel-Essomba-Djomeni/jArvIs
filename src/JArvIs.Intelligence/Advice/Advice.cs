namespace JArvIs.Intelligence.Advice;

/// <summary>Conseil de sécurité prêt à être lu par l'utilisateur (jamais une action).</summary>
public sealed record Advice(
    string Id,
    string Category,
    string Text,
    string Source,
    DateTimeOffset GeneratedAtUtc);
