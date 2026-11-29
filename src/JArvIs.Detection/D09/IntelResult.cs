namespace JArvIs.Detection.D09;

/// <summary>Résultat d'une recherche de réputation en ligne.</summary>
public sealed record IntelResult(
    IntelVerdict Verdict,
    int MaliciousCount,
    int SuspiciousCount,
    int TotalEngines);
