namespace JArvIs.Intelligence.Explanation;

/// <summary>Texte produit par un fournisseur, avec sa source (local, en ligne).</summary>
public sealed record LlmResult(string Text, string Source);
