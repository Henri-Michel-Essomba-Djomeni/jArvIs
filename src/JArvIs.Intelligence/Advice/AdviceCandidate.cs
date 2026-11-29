namespace JArvIs.Intelligence.Advice;

/// <summary>Candidat de conseil avant sélection finale et éventuelle reformulation.</summary>
public sealed record AdviceCandidate(
    string Id,
    string Category,
    string FallbackText,
    int Priority);
