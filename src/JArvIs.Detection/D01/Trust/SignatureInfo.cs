namespace JArvIs.Detection.D01.Trust;

/// <summary>Résultat de la vérification de signature Authenticode.</summary>
public sealed record SignatureInfo(bool IsValid, string? Publisher);
