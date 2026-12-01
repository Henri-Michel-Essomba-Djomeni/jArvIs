namespace JArvIs.Intelligence.Explanation;

/// <summary>Un texte à lire et sa source (local, en ligne, hors-ligne).</summary>
public sealed record ExplanationResult(string Text, string Source);
